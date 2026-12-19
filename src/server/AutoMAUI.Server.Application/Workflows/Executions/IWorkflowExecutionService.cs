using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Executions;

/// <summary>
/// Defines application use cases for starting, inspecting, listing, and canceling workflow executions.
/// </summary>
public interface IWorkflowExecutionService
{
    /// <summary>
    /// Starts an execution using the current latest immutable revision of the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or failure details.</returns>
    Task<ApplicationResult<WorkflowExecutionRecord>> StartLatestAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts an execution bound to a specific immutable revision of the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="revisionId">The immutable revision identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or failure details.</returns>
    Task<ApplicationResult<WorkflowExecutionRecord>> StartRevisionAsync(
        Guid workflowId,
        Guid revisionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves an execution record by its identifier.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution record or not-found failure.</returns>
    Task<ApplicationResult<WorkflowExecutionRecord>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all execution records associated with the specified workflow.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the execution list or not-found failure.</returns>
    Task<ApplicationResult<IReadOnlyList<WorkflowExecutionRecord>>> ListByWorkflowIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests cancellation of an execution and reconciles its persisted status.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the reconciled execution record or failure details.</returns>
    Task<ApplicationResult<WorkflowExecutionRecord>> CancelAsync(
        Guid executionId,
        CancellationToken cancellationToken = default);
}
