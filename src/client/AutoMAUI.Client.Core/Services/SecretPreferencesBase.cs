using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Shared implementation of <see cref="ISecretPreferences"/> coordinating platform-specific temporary credential storage
/// with the authenticated write-only AutoMAUI Server Secret Management API.
/// </summary>
/// <param name="localStore">Platform-specific local secure store (SecureStorage on MAUI, DPAPI/OS-encrypted on Console, in-memory-only on WASM).</param>
/// <param name="secretsApiClient">Typed HTTP client for <c>/api/v1/secrets</c>.</param>
/// <param name="storageDescription">Human-readable description of the active storage backend.</param>
public class SecretPreferencesBase(
    ISecretStore localStore,
    ISecretsApiClient secretsApiClient,
    string storageDescription = "In-memory temporary storage (browser/host volatile)") : ISecretPreferences
{
    /// <inheritdoc />
    public virtual bool SupportsPersistentLocalStorage => localStore.IsSupported;

    /// <inheritdoc />
    public virtual string StorageDescription => storageDescription;

    /// <inheritdoc />
    public Task SaveTemporarySecretAsync(string key, string plaintextValue, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(plaintextValue);
        return localStore.SetAsync(key, plaintextValue, cancellationToken);
    }

    /// <inheritdoc />
    public Task<string?> GetTemporarySecretAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return localStore.GetAsync(key, cancellationToken);
    }

    /// <inheritdoc />
    public Task ClearTemporarySecretAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return localStore.RemoveAsync(key, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ApiResult<SecretMetadataResponse>> SubmitSecretAsync(
        string reference,
        string plaintextValue,
        ComputeProviderKind? provider = null,
        string? category = null,
        string? description = null,
        bool rotateIfExists = true,
        string? clearTemporaryKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintextValue);

        var normalized = NormalizeReference(reference);

        ApiResult<SecretMetadataResponse> result;
        if (rotateIfExists)
        {
            result = await secretsApiClient.RotateAsync(
                normalized,
                new RotateSecretRequest(plaintextValue, provider, category, description),
                cancellationToken);
        }
        else
        {
            result = await secretsApiClient.CreateAsync(
                new CreateSecretRequest(normalized, plaintextValue, provider, category, description),
                cancellationToken);
        }

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(clearTemporaryKey))
        {
            await ClearTemporarySecretAsync(clearTemporaryKey, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc />
    public Task<ApiResult<SecretMetadataResponse>> GetSecretMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        return secretsApiClient.GetMetadataAsync(NormalizeReference(reference), cancellationToken);
    }

    /// <inheritdoc />
    public Task<ApiResult<SecretListResponse>> ListSecretMetadataAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default) =>
        secretsApiClient.ListAsync(provider, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<SecretReferenceValidationResponse>> ValidateSecretReferenceAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        return secretsApiClient.ValidateAsync(reference.Trim(), cancellationToken);
    }

    /// <inheritdoc />
    public Task<ApiResult<bool>> DeleteSecretAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        return secretsApiClient.DeleteAsync(NormalizeReference(reference), cancellationToken);
    }

    /// <summary>
    /// Normalizes a secret key into canonical <c>secret:&lt;name&gt;</c> format.
    /// </summary>
    private static string NormalizeReference(string raw)
    {
        var trimmed = raw.Trim().ToLowerInvariant();
        return trimmed.StartsWith("secret:", StringComparison.Ordinal) ? trimmed : $"secret:{trimmed}";
    }
}
