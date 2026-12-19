using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Api.Contracts;
using AutoMAUI.Client.Shared.Api.Errors;

namespace AutoMAUI.Client.Shared.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server health endpoints (<c>/health/live</c> and <c>/health/ready</c>).
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class ServerHealthApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IServerHealthApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<ServerHealthResponse>> GetLiveAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ServerHealthResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "health/live",
            options.HealthCheckTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ServerHealthResponse>> GetReadyAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ServerHealthResponse>(
            httpClient,
            options,
            HttpMethod.Get,
            "health/ready",
            options.HealthCheckTimeout,
            cancellationToken);
}
