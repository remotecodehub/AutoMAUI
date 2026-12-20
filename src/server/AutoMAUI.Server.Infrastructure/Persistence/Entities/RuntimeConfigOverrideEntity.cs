namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity storing Root-managed, allowlisted non-secret runtime configuration overrides.
/// Secret values are NEVER stored in this table; they are always stored in <see cref="EncryptedSecretEntity"/> via <c>ISecretStore</c>.
/// </summary>
internal sealed class RuntimeConfigOverrideEntity
{
    /// <summary>Gets or sets the unique allowlisted configuration key (e.g. <c>Inference:Endpoint</c>).</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the logical category of the configuration key.</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>Gets or sets the non-secret string value of the override.</summary>
    public string? Value { get; set; }

    /// <summary>Gets or sets the actor user identifier that last updated this override.</summary>
    public string UpdatedByUserId { get; set; } = string.Empty;

    /// <summary>Gets or sets the UTC timestamp of the last update.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
