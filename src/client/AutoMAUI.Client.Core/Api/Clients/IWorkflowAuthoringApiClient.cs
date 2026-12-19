using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Provides typed HTTP access to the Elsa-aligned Server workflow authoring catalog,
/// authoring validation/save endpoints, and workflow proposal endpoints.
/// </summary>
public interface IWorkflowAuthoringApiClient
{
    /// <summary>
    /// Retrieves the live Elsa-aligned authoring catalog from <c>GET /api/v1/workflows/authoring/catalog</c>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the catalog or a structured error.</returns>
    Task<ApiResult<WorkflowAuthoringCatalogResponse>> GetCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a candidate workflow definition against Elsa activity contracts and active custom manifests
    /// via <c>POST /api/v1/workflows/authoring/validate</c>.
    /// </summary>
    /// <param name="request">The candidate workflow definition.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing structured validation diagnostics.</returns>
    Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(
        ValidateWorkflowRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and persists a manually authored workflow definition via <c>POST /api/v1/workflows/authoring</c>.
    /// </summary>
    /// <param name="request">The workflow creation payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the created workflow detail.</returns>
    Task<ApiResult<WorkflowDetailResponse>> CreateAsync(
        CreateWorkflowRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and updates an existing workflow via <c>PUT /api/v1/workflows/authoring/{workflowId}</c>.
    /// </summary>
    /// <param name="workflowId">The target workflow identifier.</param>
    /// <param name="request">The workflow update payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the updated workflow detail.</returns>
    Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(
        Guid workflowId,
        UpdateWorkflowRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a natural-language workflow proposal via <c>POST /api/v1/workflows/proposals/generate</c>.
    /// </summary>
    /// <param name="request">The proposal generation request.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the unpersisted draft proposal.</returns>
    Task<ApiResult<WorkflowProposalResponse>> GenerateProposalAsync(
        GenerateWorkflowProposalRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Explicitly approves and persists a validated workflow proposal via <c>POST /api/v1/workflows/proposals/approve</c>.
    /// </summary>
    /// <param name="request">The approval request.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the persisted workflow detail.</returns>
    Task<ApiResult<WorkflowDetailResponse>> ApproveProposalAsync(
        ApproveWorkflowProposalRequest request,
        CancellationToken cancellationToken = default);
}
