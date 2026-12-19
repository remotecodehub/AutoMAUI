using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server inference endpoints (<c>/api/inference/status</c>,
/// <c>/api/inference/warmup</c>, and <c>/api/inference/chat</c>).
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class InferenceApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IInferenceApiClient
{
    /// <summary>
    /// Minimum timeout applied to chat generation requests so slower GPU/CPU inference can respond cleanly.
    /// </summary>
    private static readonly TimeSpan MinChatTimeout = TimeSpan.FromSeconds(60);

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

    /// <inheritdoc />
    public Task<ApiResult<InferenceChatResponse>> ChatAsync(
        InferenceChatRequest request,
        CancellationToken cancellationToken = default)
    {
        var timeout = options.RequestTimeout > MinChatTimeout ? options.RequestTimeout : MinChatTimeout;
        return ServerApiHttpExecutor.SendJsonAsync<InferenceChatRequest, InferenceChatResponse>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/inference/chat",
            request,
            timeout,
            cancellationToken);
    }
}
