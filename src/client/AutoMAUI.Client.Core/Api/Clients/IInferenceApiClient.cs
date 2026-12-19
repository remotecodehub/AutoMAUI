using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Provides typed HTTP access to the AutoMAUI Server inference status, warm-up, and operational test-chat endpoints.
/// </summary>
public interface IInferenceApiClient
{
    /// <summary>
    /// Retrieves the current inference provider status via <c>GET /api/inference/status</c>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the provider status or a structured error.</returns>
    Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests asynchronous, best-effort warm-up via <c>POST /api/inference/warmup?wait=false</c>.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the resulting provider status or a structured error.</returns>
    Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends an operational test chat prompt through the Server boundary via <c>POST /api/inference/chat</c>.
    /// </summary>
    /// <param name="request">The bounded chat test request payload.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the assistant response or a structured error.</returns>
    Task<ApiResult<InferenceChatResponse>> ChatAsync(
        InferenceChatRequest request,
        CancellationToken cancellationToken = default);
}
