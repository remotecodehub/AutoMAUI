namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret metadata describing an issued API key. Never contains the plaintext key or its hash.
/// </summary>
/// <param name="Id">The API key identifier.</param>
/// <param name="Name">Human-readable key name.</param>
/// <param name="KeyPrefix">Safe non-secret prefix for identification (e.g. <c>amk_1a2b3c4d</c>).</param>
/// <param name="OwnerUserId">Owner user identifier.</param>
/// <param name="Scopes">Explicit permission scopes granted to this key.</param>
/// <param name="CreatedAtUtc">UTC creation timestamp.</param>
/// <param name="ExpiresAtUtc">Optional UTC expiration timestamp.</param>
/// <param name="RevokedAtUtc">Optional UTC revocation timestamp.</param>
/// <param name="LastUsedAtUtc">Optional UTC last-used timestamp.</param>
/// <param name="IsActive">True when the key is neither revoked nor expired.</param>
public sealed record ApiKeyMetadata(
    Guid Id,
    string Name,
    string KeyPrefix,
    string OwnerUserId,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    bool IsActive);
