using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Provides typed HTTP access to AutoMAUI Server workflow execution endpoints.
/// </summary>
public interface IWorkflowExecutionsApiClient
{
    /// <summary>
    /// Starts an execution for the latest immutable revision via <c>POST /api/workflows/{id}/executions</c>.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the created execution record or a structured error.</returns>
    Task<ApiResult<WorkflowExecutionResponse>> StartLatestAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts an execution for a specific revision via <c>POST /api/workflows/{id}/revisions/{revisionId}/executions</c>.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="revisionId">The immutable revision identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the created execution record or a structured error.</returns>
    Task<ApiResult<WorkflowExecutionResponse>> StartRevisionAsync(
        Guid workflowId,
        Guid revisionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists executions for a workflow via <c>GET /api/workflows/{id}/executions</c>.
    /// </summary>
    /// <param name="workflowId">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the execution records or a structured error.</returns>
    Task<ApiResult<IReadOnlyList<WorkflowExecutionResponse>>> ListByWorkflowAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single execution record via <c>GET /api/executions/{executionId}</c>.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the execution record or a structured error.</returns>
    Task<ApiResult<WorkflowExecutionResponse>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests cancellation of an execution via <c>POST /api/executions/{executionId}/cancel</c>.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the reconciled execution record or a structured error.</returns>
    Task<ApiResult<WorkflowExecutionResponse>> CancelAsync(
        Guid executionId,
        CancellationToken cancellationToken = default);
}
