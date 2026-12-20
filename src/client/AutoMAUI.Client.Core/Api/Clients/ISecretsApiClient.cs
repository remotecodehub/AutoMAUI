using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Typed HTTP client abstraction for the write-only AutoMAUI Server Secret Management API (<c>/api/v1/secrets</c>).
/// </summary>
public interface ISecretsApiClient
{
    /// <summary>Lists non-secret metadata for stored secrets, optionally filtered by provider.</summary>
    Task<ApiResult<SecretListResponse>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves non-secret metadata for a single secret reference.</summary>
    Task<ApiResult<SecretMetadataResponse>> GetMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default);

    /// <summary>Creates a new encrypted secret (write-only) and returns its stable reference and metadata.</summary>
    Task<ApiResult<SecretMetadataResponse>> CreateAsync(
        CreateSecretRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Rotates or updates an existing encrypted secret (write-only) without recreating profiles.</summary>
    Task<ApiResult<SecretMetadataResponse>> RotateAsync(
        string reference,
        RotateSecretRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes an encrypted secret from the Server store.</summary>
    Task<ApiResult<bool>> DeleteAsync(
        string reference,
        CancellationToken cancellationToken = default);

    /// <summary>Validates any <c>secret:...</c> or legacy <c>env:...</c> reference without exposing its value.</summary>
    Task<ApiResult<SecretReferenceValidationResponse>> ValidateAsync(
        string reference,
        CancellationToken cancellationToken = default);
}
