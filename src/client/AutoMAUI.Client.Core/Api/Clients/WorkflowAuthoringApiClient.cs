using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for <c>/api/v1/workflows/authoring</c> and <c>/api/v1/workflows/proposals</c>.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class WorkflowAuthoringApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IWorkflowAuthoringApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<WorkflowAuthoringCatalogResponse>> GetCatalogAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowAuthoringCatalogResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/v1/workflows/authoring/catalog",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ValidateWorkflowResponse>> ValidateAsync(
        ValidateWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ValidateWorkflowRequest, ValidateWorkflowResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/workflows/authoring/validate",
            request,
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowDetailResponse>> CreateAsync(
        CreateWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<CreateWorkflowRequest, WorkflowDetailResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/workflows/authoring",
            request,
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(
        Guid workflowId,
        UpdateWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<UpdateWorkflowRequest, WorkflowDetailResponse>(
            httpClient,
            options,
            HttpMethod.Put,
            $"api/v1/workflows/authoring/{workflowId:D}",
            request,
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowProposalResponse>> GenerateProposalAsync(
        GenerateWorkflowProposalRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<GenerateWorkflowProposalRequest, WorkflowProposalResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/workflows/proposals/generate",
            request,
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 60)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowDetailResponse>> ApproveProposalAsync(
        ApproveWorkflowProposalRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ApproveWorkflowProposalRequest, WorkflowDetailResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/workflows/proposals/approve",
            request,
            options.RequestTimeout,
            cancellationToken);
}
