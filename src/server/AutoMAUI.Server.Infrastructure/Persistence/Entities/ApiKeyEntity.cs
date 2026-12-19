namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity for scoped API keys. Stores only the SHA-256 hex digest of the key, never the plaintext secret.
/// </summary>
internal sealed class ApiKeyEntity
{
    /// <summary>
    /// Gets or sets the unique API key identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the human-readable API key name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the non-secret identifying prefix (e.g. <c>amk_1a2b3c4d</c>).
    /// </summary>
    public string KeyPrefix { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SHA-256 hex digest of the full API key.
    /// </summary>
    public string KeyHash { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Identity user ID of the key owner.
    /// </summary>
    public string OwnerUserId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the JSON-serialized list of granted permission scopes.
    /// </summary>
    public string ScopesJson { get; set; } = "[]";

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC expiration timestamp.
    /// </summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC revocation timestamp.
    /// </summary>
    public DateTimeOffset? RevokedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC timestamp of the most recent authenticated use.
    /// </summary>
    public DateTimeOffset? LastUsedAtUtc { get; set; }
}
