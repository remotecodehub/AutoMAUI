using System.Collections.Concurrent;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using Elsa.Workflows;
using Elsa.Workflows.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Executes translated AutoMAUI workflow revisions deterministically using the Elsa Workflows core engine.
/// </summary>
/// <param name="serviceScopeFactory">The DI scope factory used to resolve scoped Elsa and persistence services.</param>
/// <param name="translator">The translator converting immutable revisions into Elsa workflows.</param>
/// <param name="executionOptions">The configured execution timeout and runtime options.</param>
/// <param name="applicationLifetime">Host shutdown notifications to cancel in-flight executions cleanly.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
/// <param name="logger">The structured logger for execution diagnostics.</param>
internal sealed class ElsaWorkflowExecutionEngine(
    IServiceScopeFactory serviceScopeFactory,
    ElsaWorkflowTranslator translator,
    IOptions<WorkflowExecutionOptions> executionOptions,
    IHostApplicationLifetime applicationLifetime,
    TimeProvider timeProvider,
    ILogger<ElsaWorkflowExecutionEngine> logger) : IWorkflowExecutionRuntime
{
    /// <summary>
    /// Tracks active cancellation token sources keyed by execution identifier for cancellation propagation.
    /// </summary>
    private readonly ConcurrentDictionary<WorkflowExecutionId, CancellationTokenSource> _activeExecutions = new();

    /// <summary>
    /// Translates and executes the specified immutable workflow revision through Elsa.
    /// </summary>
    /// <param name="execution">The persisted pending execution record.</param>
    /// <param name="revision">The immutable workflow revision to execute.</param>
    /// <param name="cancellationToken">A token that cancels the execution request.</param>
    /// <returns>A <see cref="WorkflowRuntimeExecutionOutcome"/> describing the terminal runtime state.</returns>
    public async Task<WorkflowRuntimeExecutionOutcome> ExecuteAsync(
        WorkflowExecutionRecord execution,
        WorkflowRevision revision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(execution);
        ArgumentNullException.ThrowIfNull(revision);

        var elsaWorkflow = translator.Translate(revision);
        var startedAt = timeProvider.GetUtcNow();
        var correlationId = execution.Id.ToString();

        using var manualCancelSource = new CancellationTokenSource();
        using var timeoutSource = new CancellationTokenSource(
            TimeSpan.FromSeconds(executionOptions.Value.ExecutionTimeoutSeconds));
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            manualCancelSource.Token,
            timeoutSource.Token,
            applicationLifetime.ApplicationStopping);
        using var elsaCancelSource = new CancellationTokenSource();

        var executionFinished = 0;

        // Forward cancellation into Elsa's token inside a guarded callback.
        // Elsa's WorkflowExecutionContext registers CancelWorkflow() on the supplied token, which throws
        // "Cannot transition from Faulted to Cancelled" if cancellation races with a terminal fault.
        // Uncaught exceptions inside TimerQueueTimer cancellation callbacks crash the host process.
        using var cancelForwardRegistration = linkedSource.Token.Register(() =>
        {
            if (Volatile.Read(ref executionFinished) != 0)
            {
                return;
            }

            try
            {
                elsaCancelSource.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (AggregateException ex) when (IsBenignElsaCancelTransitionRace(ex))
            {
                logger.LogDebug(
                    ex,
                    "Ignored Elsa terminal-state cancellation transition race for execution {ExecutionId}.",
                    execution.Id);
            }
        });

        _activeExecutions[execution.Id] = manualCancelSource;

        try
        {
            await PersistRunningStateAsync(execution, correlationId, startedAt, linkedSource.Token);

            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var workflowRunner = scope.ServiceProvider.GetRequiredService<IWorkflowRunner>();

            var runOptions = new RunWorkflowOptions
            {
                CorrelationId = correlationId
            };

            logger.LogInformation(
                "Starting Elsa execution {ExecutionId} for workflow {WorkflowId} revision {RevisionNumber}.",
                execution.Id,
                revision.WorkflowId,
                revision.RevisionNumber);

            var result = await workflowRunner.RunAsync(elsaWorkflow, runOptions, elsaCancelSource.Token);
            Interlocked.Exchange(ref executionFinished, 1);

            var workflowState = result.WorkflowState;
            var runtimeInstanceId = string.IsNullOrWhiteSpace(workflowState.Id) ? correlationId : workflowState.Id;
            var completedAt = workflowState.FinishedAt ?? timeProvider.GetUtcNow();
            var persistedOutputs = WorkflowStepOutputBag.TryGet(result.WorkflowExecutionContext)?.PersistedOutputs;

            return MapWorkflowStateOutcome(
                workflowState,
                runtimeInstanceId,
                startedAt,
                completedAt,
                persistedOutputs,
                linkedSource.IsCancellationRequested);
        }
        catch (WorkflowActivityExecutionException exception)
        {
            logger.LogWarning(
                exception,
                "Elsa execution {ExecutionId} failed due to activity error: {SafeMessage}",
                execution.Id,
                exception.SafeMessage);

            return new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Failed,
                execution.RuntimeInstanceId ?? correlationId,
                startedAt,
                timeProvider.GetUtcNow(),
                exception.SafeMessage);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation(
                "Elsa execution {ExecutionId} was canceled.",
                execution.Id);

            return new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Canceled,
                execution.RuntimeInstanceId ?? correlationId,
                startedAt,
                timeProvider.GetUtcNow(),
                SafeFailureMessage: null);
        }
        finally
        {
            Interlocked.Exchange(ref executionFinished, 1);
            _activeExecutions.TryRemove(execution.Id, out _);
        }
    }

    /// <summary>
    /// Signals cancellation for an active Elsa workflow execution when still running.
    /// </summary>
    /// <param name="executionId">The identifier of the execution to cancel.</param>
    /// <param name="cancellationToken">A token that cancels the cancellation request.</param>
    /// <returns><see langword="true"/> if an active execution was signaled; otherwise <see langword="false"/>.</returns>
    public Task<bool> RequestCancellationAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_activeExecutions.TryGetValue(executionId, out var cancellationSource))
        {
            return Task.FromResult(false);
        }

        try
        {
            cancellationSource.Cancel();
            return Task.FromResult(true);
        }
        catch (ObjectDisposedException)
        {
            return Task.FromResult(false);
        }
        catch (AggregateException ex) when (IsBenignElsaCancelTransitionRace(ex))
        {
            logger.LogDebug(
                ex,
                "Ignored Elsa terminal-state cancellation transition race while cancelling execution {ExecutionId}.",
                executionId);
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// Determines whether an <see cref="AggregateException"/> raised during cancellation consists solely
    /// of Elsa's terminal-state transition guard (<c>Cannot transition from ... to Cancelled</c>).
    /// </summary>
    /// <param name="exception">The aggregate exception raised by cancellation callbacks.</param>
    /// <returns><see langword="true"/> when every inner exception is Elsa's benign terminal-state cancellation race.</returns>
    private static bool IsBenignElsaCancelTransitionRace(AggregateException exception)
    {
        var innerExceptions = exception.Flatten().InnerExceptions;
        return innerExceptions.Count > 0 && innerExceptions.All(static inner =>
            inner.Message.Contains("Cannot transition from", StringComparison.Ordinal) &&
            inner.Message.Contains("to Cancelled", StringComparison.Ordinal));
    }

    /// <summary>
    /// Marks and persists the execution record as <see cref="WorkflowExecutionStatus.Running"/> before invoking Elsa.
    /// </summary>
    /// <param name="execution">The execution record to transition.</param>
    /// <param name="runtimeCorrelationId">The correlation identifier assigned to the runtime invocation.</param>
    /// <param name="startedAt">The UTC timestamp when execution started.</param>
    /// <param name="cancellationToken">A token that cancels the persistence update.</param>
    /// <returns>A task representing the asynchronous update.</returns>
    private async Task PersistRunningStateAsync(
        WorkflowExecutionRecord execution,
        string runtimeCorrelationId,
        DateTimeOffset startedAt,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        execution.MarkRunning(runtimeCorrelationId, startedAt);

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionRepository>();
        await repository.UpdateAsync(execution, CancellationToken.None);
    }

    /// <summary>
    /// Translates Elsa's <see cref="global::Elsa.Workflows.State.WorkflowState"/> into a runtime-agnostic outcome.
    /// </summary>
    /// <param name="workflowState">The Elsa workflow state returned by the runner.</param>
    /// <param name="runtimeInstanceId">The resolved runtime correlation identifier.</param>
    /// <param name="startedAt">The UTC start timestamp.</param>
    /// <param name="completedAt">The UTC completion timestamp.</param>
    /// <returns>The mapped <see cref="WorkflowRuntimeExecutionOutcome"/>.</returns>
    private WorkflowRuntimeExecutionOutcome MapWorkflowStateOutcome(
        global::Elsa.Workflows.State.WorkflowState workflowState,
        string runtimeInstanceId,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt,
        IReadOnlyDictionary<string, string>? persistedOutputs,
        bool cancellationRequested)
    {
        if (workflowState.SubStatus == WorkflowSubStatus.Cancelled || cancellationRequested)
        {
            return new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Canceled,
                runtimeInstanceId,
                startedAt,
                completedAt,
                SafeFailureMessage: null,
                persistedOutputs);
        }

        if (workflowState.SubStatus == WorkflowSubStatus.Faulted || workflowState.Incidents.Count > 0)
        {
            logger.LogWarning(
                "Elsa workflow instance {RuntimeInstanceId} faulted with {IncidentCount} incident(s).",
                runtimeInstanceId,
                workflowState.Incidents.Count);

            var safeIncidentMessage = ExtractSafeIncidentMessage(workflowState);

            return new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Failed,
                runtimeInstanceId,
                startedAt,
                completedAt,
                safeIncidentMessage,
                persistedOutputs);
        }

        if (workflowState.SubStatus == WorkflowSubStatus.Finished)
        {
            return new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Completed,
                runtimeInstanceId,
                startedAt,
                completedAt,
                SafeFailureMessage: null,
                persistedOutputs);
        }

        return new WorkflowRuntimeExecutionOutcome(
            WorkflowExecutionStatus.Failed,
            runtimeInstanceId,
            startedAt,
            completedAt,
            $"Workflow execution ended in unexpected runtime state '{workflowState.SubStatus}'.",
            persistedOutputs);
    }

    /// <summary>
    /// Extracts a sanitized failure message from Elsa incidents only when originated by <see cref="WorkflowActivityExecutionException"/>.
    /// </summary>
    /// <param name="workflowState">The faulted Elsa workflow state.</param>
    /// <returns>A safe diagnostic message without raw internal exception details.</returns>
    private static string ExtractSafeIncidentMessage(global::Elsa.Workflows.State.WorkflowState workflowState)
    {
        foreach (var incident in workflowState.Incidents)
        {
            if (incident.Exception?.Type == typeof(WorkflowActivityExecutionException) &&
                !string.IsNullOrWhiteSpace(incident.Message))
            {
                return incident.Message;
            }
        }

        return "Workflow execution faulted in the Elsa runtime.";
    }
}
