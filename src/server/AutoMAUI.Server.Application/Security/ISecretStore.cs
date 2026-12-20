using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Centralized, encrypted, persistent secret store abstraction owned by the Application layer.
/// Secret values are encrypted at rest and never exposed in API responses, metadata, or logs.
/// </summary>
public interface ISecretStore
{
    /// <summary>
    /// Prefix identifying references stored in the centralized encrypted secret store.
    /// </summary>
    const string ReferencePrefix = "secret:";

    /// <summary>
    /// Creates a new encrypted secret or rotates an existing secret value without requiring server restart.
    /// </summary>
    Task<ApplicationResult<SecretMetadata>> UpsertAsync(
        string actorUserId,
        string reference,
        string plaintextValue,
        ComputeProviderKind? provider,
        string? category,
        string? description,
        bool overwriteExisting,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Internally decrypts and returns a secret value by reference for runtime execution only.
    /// Callers must never log, serialize, or return this value through HTTP responses.
    /// </summary>
    Task<string?> GetValueAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Permanently removes a secret from the encrypted store.
    /// </summary>
    Task<ApplicationResult<bool>> DeleteAsync(
        string actorUserId,
        string reference,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a secret exists for the specified reference without decrypting or returning its value.
    /// </summary>
    Task<bool> ExistsAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves non-secret metadata for a single stored secret.
    /// </summary>
    Task<ApplicationResult<SecretMetadata>> GetMetadataAsync(
        string reference,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists non-secret metadata for stored secrets, optionally filtered by compute provider.
    /// </summary>
    Task<IReadOnlyList<SecretMetadata>> ListMetadataAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);
}
