using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server workflow management endpoints under <c>/api/workflows</c>.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class WorkflowsApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IWorkflowsApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<WorkflowSummaryResponse>>> ListAsync(
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<WorkflowSummaryResponse>>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/workflows",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowDetailResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowDetailResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/workflows/{id:D}",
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
            "api/workflows",
            request,
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowDetailResponse>> UpdateAsync(
        Guid id,
        UpdateWorkflowRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<UpdateWorkflowRequest, WorkflowDetailResponse>(
            httpClient,
            options,
            HttpMethod.Put,
            $"api/workflows/{id:D}",
            request,
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<WorkflowRevisionResponse>>> GetRevisionsAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<WorkflowRevisionResponse>>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/workflows/{id:D}/revisions",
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
            "api/workflows/validate",
            request,
            options.RequestTimeout,
            cancellationToken);
}
