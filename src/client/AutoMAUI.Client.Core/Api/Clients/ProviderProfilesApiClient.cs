using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client for AutoMAUI Server <c>/api/v1/provider-profiles</c> endpoints.</summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class ProviderProfilesApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IProviderProfilesApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<ProviderProfileListResponse>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        var route = provider.HasValue
            ? $"api/v1/provider-profiles?provider={Uri.EscapeDataString(provider.Value.ToString())}"
            : "api/v1/provider-profiles";

        return ServerApiHttpExecutor.SendAsync<ProviderProfileListResponse>(
            httpClient, options, HttpMethod.Get, route, options.RequestTimeout, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ApiResult<ProviderAccountProfileResponse>> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProviderAccountProfileResponse>(
            httpClient, options, HttpMethod.Get, $"api/v1/provider-profiles/{id:D}", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProviderAccountProfileResponse>> CreateAsync(
        CreateProviderProfileRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<CreateProviderProfileRequest, ProviderAccountProfileResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/provider-profiles", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProviderAccountProfileResponse>> UpdateAsync(
        Guid id,
        UpdateProviderProfileRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<UpdateProviderProfileRequest, ProviderAccountProfileResponse>(
            httpClient, options, HttpMethod.Put, $"api/v1/provider-profiles/{id:D}", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProviderAccountProfileResponse>> SetDefaultAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProviderAccountProfileResponse>(
            httpClient, options, HttpMethod.Post, $"api/v1/provider-profiles/{id:D}/set-default", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<ProviderProfileValidationResult>> ValidateAsync(
        Guid id,
        bool verifyWithProvider = false,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<ProviderProfileValidationResult>(
            httpClient,
            options,
            HttpMethod.Post,
            verifyWithProvider
                ? $"api/v1/provider-profiles/{id:D}/validate?verifyWithProvider=true"
                : $"api/v1/provider-profiles/{id:D}/validate",
            options.RequestTimeout,
            cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<bool>> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendNoContentAsync(
            httpClient, options, HttpMethod.Delete, $"api/v1/provider-profiles/{id:D}", options.RequestTimeout, cancellationToken);
}
