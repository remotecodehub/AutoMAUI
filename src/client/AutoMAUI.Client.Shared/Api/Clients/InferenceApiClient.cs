using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server inference readiness endpoints (<c>/api/inference/status</c> and <c>/api/inference/warmup</c>).
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class InferenceApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IInferenceApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<InferenceStatusResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "api/inference/status",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<InferenceStatusResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/inference/warmup?wait=false",
            options.RequestTimeout,
            cancellationToken);
}
