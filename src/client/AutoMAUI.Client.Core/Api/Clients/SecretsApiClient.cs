using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client for AutoMAUI Server <c>/api/v1/secrets</c> endpoints.
/// </summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class SecretsApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : ISecretsApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<SecretListResponse>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        var route = provider.HasValue
            ? $"api/v1/secrets?provider={Uri.EscapeDataString(provider.Value.ToString())}"
            : "api/v1/secrets";

        return ServerApiHttpExecutor.SendAsync<SecretListResponse>(
            httpClient, options, HttpMethod.Get, route, options.RequestTimeout, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ApiResult<SecretMetadataResponse>> GetMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<SecretMetadataResponse>(
            httpClient, options, HttpMethod.Get, $"api/v1/secrets/{Uri.EscapeDataString(reference)}", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SecretMetadataResponse>> CreateAsync(
        CreateSecretRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<CreateSecretRequest, SecretMetadataResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/secrets", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SecretMetadataResponse>> RotateAsync(
        string reference,
        RotateSecretRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<RotateSecretRequest, SecretMetadataResponse>(
            httpClient, options, HttpMethod.Put, $"api/v1/secrets/{Uri.EscapeDataString(reference)}", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<bool>> DeleteAsync(
        string reference,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendNoContentAsync(
            httpClient, options, HttpMethod.Delete, $"api/v1/secrets/{Uri.EscapeDataString(reference)}", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SecretReferenceValidationResponse>> ValidateAsync(
        string reference,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ValidateSecretReferenceRequest, SecretReferenceValidationResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/secrets/validate", new ValidateSecretReferenceRequest(reference), options.RequestTimeout, cancellationToken);
}
