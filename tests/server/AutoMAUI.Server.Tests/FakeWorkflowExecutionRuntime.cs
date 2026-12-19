using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Controllable fake implementation of <see cref="IWorkflowExecutionRuntime"/> for Application unit tests.
/// </summary>
internal sealed class FakeWorkflowExecutionRuntime : IWorkflowExecutionRuntime
{
    /// <summary>
    /// Gets or sets the delegate executed when <see cref="ExecuteAsync"/> is invoked.
    /// </summary>
    public Func<WorkflowExecutionRecord, WorkflowRevision, CancellationToken, Task<WorkflowRuntimeExecutionOutcome>> Handler { get; set; } =
        static (execution, _, _) => Task.FromResult(new WorkflowRuntimeExecutionOutcome(
            WorkflowExecutionStatus.Completed,
            $"fake-runtime-{execution.Id:N}",
            execution.CreatedAtUtc,
            execution.CreatedAtUtc.AddSeconds(1),
            SafeFailureMessage: null));

    /// <summary>
    /// Gets the list of execution identifiers for which cancellation was requested.
    /// </summary>
    public List<WorkflowExecutionId> CanceledExecutionIds { get; } = [];

    /// <summary>
    /// Executes the configured handler delegate.
    /// </summary>
    /// <param name="execution">The execution record.</param>
    /// <param name="revision">The immutable revision.</param>
    /// <param name="cancellationToken">A token that cancels execution.</param>
    /// <returns>The simulated runtime execution outcome.</returns>
    public Task<WorkflowRuntimeExecutionOutcome> ExecuteAsync(
        WorkflowExecutionRecord execution,
        WorkflowRevision revision,
        CancellationToken cancellationToken = default)
    {
        return Handler(execution, revision, cancellationToken);
    }

    /// <summary>
    /// Records the cancellation request for test assertions.
    /// </summary>
    /// <param name="executionId">The execution identifier to cancel.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns><see langword="true"/> always for the fake runtime.</returns>
    public Task<bool> RequestCancellationAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CanceledExecutionIds.Add(executionId);
        return Task.FromResult(true);
    }
}
