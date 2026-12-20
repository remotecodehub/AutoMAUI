using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Platform-independent client secret management abstraction supporting temporary secure credential staging,
/// write-only submission to the AutoMAUI Server Secret Management API, stable secret reference retrieval,
/// metadata inspection, rotation, and deletion.
/// </summary>
public interface ISecretPreferences
{
    /// <summary>
    /// Gets a value indicating whether the current host supports persistent OS-backed local secure storage
    /// (true on MAUI SecureStorage and Console OS-protected storage; false on Blazor WASM in-memory-only mode).
    /// </summary>
    bool SupportsPersistentLocalStorage { get; }

    /// <summary>
    /// Gets a non-secret human-readable description of the active client secret protection backend.
    /// </summary>
    string StorageDescription { get; }

    /// <summary>
    /// Temporarily stages a credential in the platform's secure store (or memory-only on WASM).
    /// </summary>
    Task SaveTemporarySecretAsync(string key, string plaintextValue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a temporarily staged credential by key, or <see langword="null"/> if absent.
    /// </summary>
    Task<string?> GetTemporarySecretAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears a temporarily staged credential after successful submission or cancellation.
    /// </summary>
    Task ClearTemporarySecretAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a secret write-only to the authenticated AutoMAUI Server Secret Management API,
    /// returning the stable <c>secret:...</c> reference and metadata, and clears any staged local copy on success.
    /// </summary>
    Task<ApiResult<SecretMetadataResponse>> SubmitSecretAsync(
        string reference,
        string plaintextValue,
        ComputeProviderKind? provider = null,
        string? category = null,
        string? description = null,
        bool rotateIfExists = true,
        string? clearTemporaryKey = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves non-secret metadata and rotation status for a stored secret reference.
    /// </summary>
    Task<ApiResult<SecretMetadataResponse>> GetSecretMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists non-secret metadata for secrets stored on the Server, optionally filtered by provider.
    /// </summary>
    Task<ApiResult<SecretListResponse>> ListSecretMetadataAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a <c>secret:...</c> or legacy <c>env:...</c> reference on the Server without exposing its value.
    /// </summary>
    Task<ApiResult<SecretReferenceValidationResponse>> ValidateSecretReferenceAsync(
        string reference,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a stored secret from the Server Secret Store.
    /// </summary>
    Task<ApiResult<bool>> DeleteSecretAsync(
        string reference,
        CancellationToken cancellationToken = default);
}
