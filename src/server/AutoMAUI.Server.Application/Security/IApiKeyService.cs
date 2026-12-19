using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Application service managing scoped, hashed API keys for automation and programmatic API access.
/// </summary>
public interface IApiKeyService
{
    /// <summary>
    /// Creates a new API key, storing only its SHA-256 hash and returning the plaintext key once.
    /// </summary>
    Task<ApplicationResult<ApiKeyCreationResult>> CreateAsync(
        string ownerUserId,
        IReadOnlyCollection<string> ownerPermissions,
        string name,
        IReadOnlyList<string> scopes,
        DateTimeOffset? expiresAtUtc,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists non-secret API key metadata visible to the caller.
    /// </summary>
    Task<IReadOnlyList<ApiKeyMetadata>> ListAsync(
        string? ownerUserId,
        bool includeAllUsers,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes an existing API key.
    /// </summary>
    Task<ApplicationResult<ApiKeyMetadata>> RevokeAsync(
        Guid apiKeyId,
        string actorUserId,
        bool canManageAllKeys,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a presented plaintext API key, updating last-used metadata when valid.
    /// </summary>
    Task<ApiKeyValidationResult> ValidateAsync(
        string plaintextKey,
        CancellationToken cancellationToken = default);
}
