using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Provides typed HTTP access to the AutoMAUI Server liveness and readiness health endpoints.
/// </summary>
public interface IServerHealthApiClient
{
    /// <summary>
    /// Queries <c>GET /health/live</c> to verify that the AutoMAUI Server process is responding.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the parsed liveness report or a structured failure.</returns>
    Task<ApiResult<ServerHealthResponse>> GetLiveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Queries <c>GET /health/ready</c> to verify that the AutoMAUI Server and its dependencies are ready.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>An <see cref="ApiResult{T}"/> containing the parsed readiness report or a structured failure.</returns>
    Task<ApiResult<ServerHealthResponse>> GetReadyAsync(CancellationToken cancellationToken = default);
}
