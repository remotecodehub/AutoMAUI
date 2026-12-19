using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Ports;

/// <summary>
/// Application-owned runtime port for executing immutable workflow revisions and requesting cancellation.
/// </summary>
public interface IWorkflowExecutionRuntime
{
    /// <summary>
    /// Translates and executes the specified immutable workflow revision deterministically.
    /// </summary>
    /// <param name="execution">The persisted pending execution record.</param>
    /// <param name="revision">The immutable workflow revision to execute.</param>
    /// <param name="cancellationToken">A token that cancels the execution request.</param>
    /// <returns>A <see cref="WorkflowRuntimeExecutionOutcome"/> describing the completed runtime state.</returns>
    Task<WorkflowRuntimeExecutionOutcome> ExecuteAsync(
        WorkflowExecutionRecord execution,
        WorkflowRevision revision,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests cancellation of an active runtime execution when still in progress.
    /// </summary>
    /// <param name="executionId">The identifier of the execution to cancel.</param>
    /// <param name="cancellationToken">A token that cancels the cancellation request.</param>
    /// <returns><see langword="true"/> if an active runtime execution was signaled; otherwise <see langword="false"/>.</returns>
    Task<bool> RequestCancellationAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken = default);
}
