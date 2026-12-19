using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Provides typed HTTP access to the AutoMAUI Server workflow management endpoints.
/// </summary>
public interface IWorkflowsApiClient
{
    /// <summary>
    /// Retrieves all persisted workflow summaries from <c>GET /api/workflows</c>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the workflow summaries or a structured error.</returns>
    Task<ApiResult<IReadOnlyList<WorkflowSummaryResponse>>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single workflow definition and its latest revision from <c>GET /api/workflows/{id}</c>.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the workflow detail or a structured error.</returns>
    Task<ApiResult<WorkflowDetailResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new workflow definition via <c>POST /api/workflows</c>.
    /// </summary>
    /// <param name="request">The workflow creation payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the created workflow detail or a structured error.</returns>
    Task<ApiResult<WorkflowDetailResponse>> CreateAsync(
        CreateWorkflowRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing workflow definition via <c>PUT /api/workflows/{id}</c>.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="request">The workflow update payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the updated workflow detail or a structured error.</returns>
    Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(
        Guid id,
        UpdateWorkflowRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves immutable revision history for a workflow from <c>GET /api/workflows/{id}/revisions</c>.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the ordered revisions or a structured error.</returns>
    Task<ApiResult<IReadOnlyList<WorkflowRevisionResponse>>> GetRevisionsAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a candidate workflow definition without persisting it via <c>POST /api/workflows/validate</c>.
    /// </summary>
    /// <param name="request">The candidate workflow definition payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the validation outcome or a structured error.</returns>
    Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(
        ValidateWorkflowRequest request,
        CancellationToken cancellationToken = default);
}
