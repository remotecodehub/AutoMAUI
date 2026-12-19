using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client for AutoMAUI Server <c>/api/v1/models</c> endpoints.</summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class ModelsApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IModelsApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<ModelStatusSnapshot>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ModelStatusSnapshot>(
            httpClient, options, HttpMethod.Get, "api/v1/models/status", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<IReadOnlyList<LocalModelFileInfo>>> DiscoverLocalAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<IReadOnlyList<LocalModelFileInfo>>(
            httpClient, options, HttpMethod.Get, "api/v1/models/local", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ModelStatusSnapshot>> ConfigureAsync(
        ModelConfigurationRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ModelConfigurationRequest, ModelStatusSnapshot>(
            httpClient, options, HttpMethod.Put, "api/v1/models/config", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ModelStatusSnapshot>> StartDownloadAsync(
        ModelDownloadRequest? request = null,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ModelDownloadRequest, ModelStatusSnapshot>(
            httpClient,
            options,
            HttpMethod.Post,
            "api/v1/models/download",
            request ?? new ModelDownloadRequest(),
            TimeSpan.FromSeconds(Math.Max(options.RequestTimeout.TotalSeconds, 60)),
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ModelStatusSnapshot>> CancelDownloadAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ModelStatusSnapshot>(
            httpClient, options, HttpMethod.Post, "api/v1/models/download/cancel", options.RequestTimeout, cancellationToken);
}
