using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Executions;

/// <summary>
/// Orchestrates deterministic workflow execution, validation, persistence reconciliation, and cancellation.
/// </summary>
/// <param name="workflowRepository">The persistence port for workflow definitions and revisions.</param>
/// <param name="executionRepository">The persistence port for workflow execution records.</param>
/// <param name="activityCatalog">The catalog validating runtime activity support and arguments.</param>
/// <param name="executionRuntime">The runtime port executing translated revisions.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
/// <param name="manifestActionValidator">Optional validator enforcing custom action manifest resolution and execution policy gates.</param>
public sealed class WorkflowExecutionService(
    IWorkflowRepository workflowRepository,
    IWorkflowExecutionRepository executionRepository,
    IActivityCatalog activityCatalog,
    IWorkflowExecutionRuntime executionRuntime,
    TimeProvider timeProvider,
    IManifestActionWorkflowValidator? manifestActionValidator = null) : IWorkflowExecutionService
{
    /// <summary>
    /// Starts an execution using the current latest immutable revision of the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or failure details.</returns>
    public Task<ApplicationResult<WorkflowExecutionRecord>> StartLatestAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        return StartInternalAsync(workflowId, revisionId: null, cancellationToken);
    }

    /// <summary>
    /// Starts an execution bound to a specific immutable revision of the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="revisionId">The immutable revision identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or failure details.</returns>
    public Task<ApplicationResult<WorkflowExecutionRecord>> StartRevisionAsync(
        Guid workflowId,
        Guid revisionId,
        CancellationToken cancellationToken = default)
    {
        if (revisionId == Guid.Empty)
        {
            return Task.FromResult(
                ApplicationResult<WorkflowExecutionRecord>.NotFound("Workflow revision was not found."));
        }

        return StartInternalAsync(workflowId, new WorkflowRevisionId(revisionId), cancellationToken);
    }

    /// <summary>
    /// Retrieves an execution record by its identifier.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or not-found failure.</returns>
    public async Task<ApplicationResult<WorkflowExecutionRecord>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default)
    {
        if (executionId == Guid.Empty)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound("Workflow execution was not found.");
        }

        var record = await executionRepository.GetByIdAsync(new WorkflowExecutionId(executionId), cancellationToken);
        return record is null
            ? ApplicationResult<WorkflowExecutionRecord>.NotFound($"Workflow execution '{executionId}' was not found.")
            : ApplicationResult<WorkflowExecutionRecord>.Success(record);
    }

    /// <summary>
    /// Lists all execution records associated with the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution list or not-found failure.</returns>
    public async Task<ApplicationResult<IReadOnlyList<WorkflowExecutionRecord>>> ListByWorkflowIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        if (workflowId == Guid.Empty)
        {
            return ApplicationResult<IReadOnlyList<WorkflowExecutionRecord>>.NotFound("Workflow was not found.");
        }

        var id = new WorkflowId(workflowId);
        var workflow = await workflowRepository.GetByIdAsync(id, cancellationToken);
        if (workflow is null)
        {
            return ApplicationResult<IReadOnlyList<WorkflowExecutionRecord>>.NotFound(
                $"Workflow '{workflowId}' was not found.");
        }

        var executions = await executionRepository.ListByWorkflowIdAsync(id, cancellationToken);
        return ApplicationResult<IReadOnlyList<WorkflowExecutionRecord>>.Success(executions);
    }

    /// <summary>
    /// Requests cancellation of an execution and reconciles its persisted status.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the reconciled execution record or failure details.</returns>
    public async Task<ApplicationResult<WorkflowExecutionRecord>> CancelAsync(
        Guid executionId,
        CancellationToken cancellationToken = default)
    {
        if (executionId == Guid.Empty)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound("Workflow execution was not found.");
        }

        var id = new WorkflowExecutionId(executionId);
        var record = await executionRepository.GetByIdAsync(id, cancellationToken);
        if (record is null)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound(
                $"Workflow execution '{executionId}' was not found.");
        }

        if (record.IsTerminal)
        {
            return ApplicationResult<WorkflowExecutionRecord>.Conflict(
                $"Workflow execution '{executionId}' is already in terminal state '{record.Status}'.");
        }

        await executionRuntime.RequestCancellationAsync(id, cancellationToken);

        var refreshed = await executionRepository.GetByIdAsync(id, cancellationToken) ?? record;
        if (refreshed.IsTerminal)
        {
            return ApplicationResult<WorkflowExecutionRecord>.Success(refreshed);
        }

        refreshed.MarkCanceled(refreshed.RuntimeInstanceId, refreshed.StartedAtUtc, timeProvider.GetUtcNow());
        await executionRepository.UpdateAsync(refreshed, CancellationToken.None);

        return ApplicationResult<WorkflowExecutionRecord>.Success(refreshed);
    }

    /// <summary>
    /// Shared implementation for validating, persisting, and starting execution of an immutable revision.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="revisionId">The optional specific revision identifier, or <see langword="null"/> for latest.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the reconciled execution record or failure details.</returns>
    private async Task<ApplicationResult<WorkflowExecutionRecord>> StartInternalAsync(
        Guid workflowId,
        WorkflowRevisionId? revisionId,
        CancellationToken cancellationToken)
    {
        if (workflowId == Guid.Empty)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound("Workflow was not found.");
        }

        var workflow = await workflowRepository.GetByIdAsync(new WorkflowId(workflowId), cancellationToken);
        if (workflow is null)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound($"Workflow '{workflowId}' was not found.");
        }

        if (workflow.Status != WorkflowStatus.Active)
        {
            return ApplicationResult<WorkflowExecutionRecord>.Conflict(
                $"Workflow '{workflowId}' cannot be executed while in '{workflow.Status}' status. Activate the workflow first.");
        }

        var revision = revisionId.HasValue
            ? workflow.Revisions.SingleOrDefault(item => item.Id == revisionId.Value)
            : workflow.LatestRevision;

        if (revision is null)
        {
            return ApplicationResult<WorkflowExecutionRecord>.NotFound(
                $"Revision '{revisionId}' was not found for workflow '{workflowId}'.");
        }

        var validationErrors = await ValidateRevisionForExecutionAsync(revision, cancellationToken);
        if (validationErrors.Count > 0)
        {
            return ApplicationResult<WorkflowExecutionRecord>.ValidationFailed(
                "Workflow revision cannot be executed because validation failed.",
                validationErrors);
        }

        var record = WorkflowExecutionRecord.CreatePending(revision, timeProvider.GetUtcNow());
        await executionRepository.AddAsync(record, cancellationToken);

        WorkflowRuntimeExecutionOutcome outcome;
        try
        {
            outcome = await executionRuntime.ExecuteAsync(record, revision, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            record.MarkCanceled(record.RuntimeInstanceId, record.StartedAtUtc, timeProvider.GetUtcNow());
            await executionRepository.UpdateAsync(record, CancellationToken.None);
            return ApplicationResult<WorkflowExecutionRecord>.Success(record);
        }
        catch (Exception)
        {
            record.MarkFailed(
                "The workflow runtime failed while starting or executing the workflow.",
                record.RuntimeInstanceId,
                record.StartedAtUtc,
                timeProvider.GetUtcNow());

            await executionRepository.UpdateAsync(record, CancellationToken.None);

            return ApplicationResult<WorkflowExecutionRecord>.RuntimeFailed(
                $"Execution '{record.Id}' failed to run in the workflow runtime.");
        }

        ReconcileOutcome(record, outcome);
        await executionRepository.UpdateAsync(record, CancellationToken.None);

        return ApplicationResult<WorkflowExecutionRecord>.Success(record);
    }

    /// <summary>
    /// Validates structural domain invariants, built-in activity catalog rules, and manifest-backed custom action execution gates.
    /// </summary>
    /// <param name="revision">The immutable revision to validate.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A combined list of validation errors, empty if executable.</returns>
    private async Task<IReadOnlyList<WorkflowValidationError>> ValidateRevisionForExecutionAsync(
        WorkflowRevision revision,
        CancellationToken cancellationToken)
    {
        var errors = new List<WorkflowValidationError>();

        var domainValidation = WorkflowDomainValidator.ValidateDefinition(
            revision.Name,
            revision.Description,
            revision.Steps);
        if (!domainValidation.IsValid)
        {
            errors.AddRange(domainValidation.Errors);
        }

        if (manifestActionValidator is not null)
        {
            var manifestValidation = await manifestActionValidator.ValidateStepsAsync(
                revision.Steps,
                requireExecutionReadiness: true,
                cancellationToken);
            if (!manifestValidation.IsValid)
            {
                errors.AddRange(manifestValidation.Errors);
            }
        }
        else
        {
            var catalogValidation = activityCatalog.ValidateStepsForExecution(revision.Steps);
            if (!catalogValidation.IsValid)
            {
                errors.AddRange(catalogValidation.Errors);
            }
        }

        return errors;
    }

    /// <summary>
    /// Applies a runtime execution outcome to the domain execution record.
    /// </summary>
    /// <param name="record">The domain execution record to update.</param>
    /// <param name="outcome">The outcome reported by the runtime.</param>
    private void ReconcileOutcome(WorkflowExecutionRecord record, WorkflowRuntimeExecutionOutcome outcome)
    {
        var completedAt = outcome.CompletedAtUtc ?? timeProvider.GetUtcNow();

        switch (outcome.FinalStatus)
        {
            case WorkflowExecutionStatus.Completed:
                record.MarkCompleted(outcome.RuntimeInstanceId, outcome.StartedAtUtc, completedAt, outcome.Outputs);
                break;

            case WorkflowExecutionStatus.Canceled:
                record.MarkCanceled(outcome.RuntimeInstanceId, outcome.StartedAtUtc, completedAt);
                break;

            default:
                record.MarkFailed(
                    outcome.SafeFailureMessage ?? "Workflow execution failed in the runtime.",
                    outcome.RuntimeInstanceId,
                    outcome.StartedAtUtc,
                    completedAt,
                    outcome.Outputs);
                break;
        }
    }
}
