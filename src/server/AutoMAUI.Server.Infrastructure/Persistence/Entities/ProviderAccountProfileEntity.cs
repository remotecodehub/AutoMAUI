namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity for a multi-account external compute provider profile.
/// Stores only external secret references and non-secret metadata, never raw credentials.
/// </summary>
internal sealed class ProviderAccountProfileEntity
{
    /// <summary>
    /// Gets or sets the unique profile identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the compute provider enum integer value.
    /// </summary>
    public int Provider { get; set; }

    /// <summary>
    /// Gets or sets the unique profile display name within the provider.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional non-secret account label (for example, email or handle).
    /// </summary>
    public string? AccountLabel { get; set; }

    /// <summary>
    /// Gets or sets the external secret reference key (for example, <c>env:RUNPOD_API_KEY_ALT</c>).
    /// </summary>
    public string? SecretReference { get; set; }

    /// <summary>
    /// Gets or sets optional non-secret provider metadata JSON.
    /// </summary>
    public string? ProviderMetadataJson { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this profile is the explicit default for its provider.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this profile is enabled for selection.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last-updated timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC timestamp when this profile was last used in provisioning.
    /// </summary>
    public DateTimeOffset? LastUsedAtUtc { get; set; }
}
