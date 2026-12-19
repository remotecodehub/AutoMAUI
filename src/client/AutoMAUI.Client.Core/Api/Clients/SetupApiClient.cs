using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client for AutoMAUI Server <c>/api/v1/setup</c> endpoints.</summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class SetupApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : ISetupApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<SetupStatusReport>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SetupStatusReport>(
            httpClient, options, HttpMethod.Get, "api/v1/setup/status", options.RequestTimeout, cancellationToken);
}
