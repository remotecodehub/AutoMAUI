using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server workflow execution endpoints.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class WorkflowExecutionsApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IWorkflowExecutionsApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<WorkflowExecutionResponse>> StartLatestAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowExecutionResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/workflows/{workflowId:D}/executions",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowExecutionResponse>> StartRevisionAsync(
        Guid workflowId,
        Guid revisionId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowExecutionResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/workflows/{workflowId:D}/revisions/{revisionId:D}/executions",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<WorkflowExecutionResponse>>> ListByWorkflowAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<WorkflowExecutionResponse>>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/workflows/{workflowId:D}/executions",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowExecutionResponse>> GetByIdAsync(
        Guid executionId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowExecutionResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            $"api/executions/{executionId:D}",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<WorkflowExecutionResponse>> CancelAsync(
        Guid executionId,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<WorkflowExecutionResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            $"api/executions/{executionId:D}/cancel",
            options.RequestTimeout,
            cancellationToken);
}
