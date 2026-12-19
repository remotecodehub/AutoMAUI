namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity representing a registered custom action manifest and its current lifecycle metadata.
/// </summary>
internal sealed class CustomManifestRegistrationEntity
{
    /// <summary>
    /// Gets or sets the internal registration primary key.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the normalized stable manifest identifier.
    /// </summary>
    public string ManifestId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the normalized owner/tenant scope.
    /// </summary>
    public string OwnerScope { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest SemVer 2.0.0 version string.
    /// </summary>
    public string CurrentVersion { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest schema version string.
    /// </summary>
    public string SchemaVersion { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest display name.
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest description.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest publisher name.
    /// </summary>
    public string Publisher { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest package identifier for efficient querying.
    /// </summary>
    public string PackageId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest package distribution type for filtering.
    /// </summary>
    public string DistributionType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the latest primary execution target.
    /// </summary>
    public string ExecutionTarget { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the lifecycle status integer value.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets the optimistic concurrency version counter.
    /// </summary>
    public int ConcurrencyVersion { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last-updated timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC deactivation timestamp.
    /// </summary>
    public DateTimeOffset? DeactivatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC removal timestamp.
    /// </summary>
    public DateTimeOffset? RemovedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the navigation collection of immutable manifest versions.
    /// </summary>
    public List<CustomManifestVersionEntity> Versions { get; set; } = [];

    /// <summary>
    /// Gets or sets the navigation collection of indexed actions for fast querying.
    /// </summary>
    public List<CustomManifestActionIndexEntity> IndexedActions { get; set; } = [];
}
