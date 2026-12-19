namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity representing an immutable, validated version snapshot of a registered custom action manifest.
/// </summary>
internal sealed class CustomManifestVersionEntity
{
    /// <summary>
    /// Gets or sets the unique version record identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the foreign key to the owning <see cref="CustomManifestRegistrationEntity"/>.
    /// </summary>
    public Guid RegistrationId { get; set; }

    /// <summary>
    /// Gets or sets the stable manifest identifier.
    /// </summary>
    public string ManifestId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the canonical SemVer 2.0.0 version string.
    /// </summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the custom manifest schema version.
    /// </summary>
    public string SchemaVersion { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the custom manifest format identifier.
    /// </summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display name declared in this version.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description declared in this version.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the publisher declared in this version.
    /// </summary>
    public string Publisher { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional license identifier.
    /// </summary>
    public string? License { get; set; }

    /// <summary>
    /// Gets or sets the optional homepage URL metadata.
    /// </summary>
    public string? HomepageUrl { get; set; }

    /// <summary>
    /// Gets or sets the serialized normalized package metadata JSON.
    /// </summary>
    public string PackageJson { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the serialized normalized compatibility metadata JSON.
    /// </summary>
    public string CompatibilityJson { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the serialized normalized dependencies JSON.
    /// </summary>
    public string DependenciesJson { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the serialized normalized actions metadata JSON.
    /// </summary>
    public string ActionsJson { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional serialized deprecation metadata JSON.
    /// </summary>
    public string? DeprecationJson { get; set; }

    /// <summary>
    /// Gets or sets the original validated manifest JSON preserved verbatim.
    /// </summary>
    public string RawManifestJson { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the public root manifest version used during validation.
    /// </summary>
    public string ValidatedByRootManifestVersion { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the UTC registration timestamp.
    /// </summary>
    public DateTimeOffset RegisteredAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the actor identifier who registered this version.
    /// </summary>
    public string RegisteredBy { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the navigation reference to the owning registration.
    /// </summary>
    public CustomManifestRegistrationEntity? Registration { get; set; }
}
