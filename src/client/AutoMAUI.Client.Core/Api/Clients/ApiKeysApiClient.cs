using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client for AutoMAUI Server <c>/api/v1/api-keys</c> endpoints.</summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class ApiKeysApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IApiKeysApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<SelectablePermissionsResponse>> ListSelectablePermissionsAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SelectablePermissionsResponse>(
            httpClient, options, HttpMethod.Get, "api/v1/api-keys/permissions", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ApiKeyListResponse>> ListAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ApiKeyListResponse>(
            httpClient, options, HttpMethod.Get, "api/v1/api-keys", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ApiKeyCreationResult>> CreateAsync(
        CreateApiKeyRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<CreateApiKeyRequest, ApiKeyCreationResult>(
            httpClient, options, HttpMethod.Post, "api/v1/api-keys", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ApiKeyMetadata>> RevokeAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ApiKeyMetadata>(
            httpClient, options, HttpMethod.Delete, $"api/v1/api-keys/{id:D}", options.RequestTimeout, cancellationToken);
}
