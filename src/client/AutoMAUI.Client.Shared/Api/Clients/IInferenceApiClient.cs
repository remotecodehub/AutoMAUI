using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Provides typed HTTP access to the AutoMAUI Server inference status and warm-up endpoints.
/// </summary>
public interface IInferenceApiClient
{
    /// <summary>
    /// Retrieves the current inference provider status via <c>GET /api/inference/status</c> without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the provider status or a structured error.</returns>
    Task<ApiResult<InferenceStatusResponse>> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests asynchronous, best-effort warm-up via <c>POST /api/inference/warmup?wait=false</c>.
    /// Handles both HTTP 200 (ready/completed) and HTTP 202 (in-progress) responses.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the resulting provider status or a structured error.</returns>
    Task<ApiResult<InferenceStatusResponse>> RequestWarmUpAsync(CancellationToken cancellationToken = default);
}
