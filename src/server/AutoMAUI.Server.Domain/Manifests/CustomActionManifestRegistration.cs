namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Aggregate root representing a registered custom action manifest, its lifecycle state,
/// ownership scope, and immutable version history.
/// </summary>
public sealed class CustomActionManifestRegistration
{
    /// <summary>
    /// Backing collection of immutable registered versions ordered by ascending SemVer precedence.
    /// </summary>
    private readonly List<RegisteredManifestVersion> _versions;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomActionManifestRegistration"/> class.
    /// </summary>
    /// <param name="id">The internal registration primary key.</param>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="ownerScope">The ownership/tenant scope.</param>
    /// <param name="status">The current lifecycle status.</param>
    /// <param name="concurrencyVersion">The optimistic concurrency version counter.</param>
    /// <param name="createdAtUtc">The initial registration UTC timestamp.</param>
    /// <param name="updatedAtUtc">The last update UTC timestamp.</param>
    /// <param name="deactivatedAtUtc">Optional UTC timestamp when deactivated.</param>
    /// <param name="removedAtUtc">Optional UTC timestamp when removed.</param>
    /// <param name="versions">The non-empty collection of immutable manifest versions.</param>
    private CustomActionManifestRegistration(
        Guid id,
        string manifestId,
        string ownerScope,
        ManifestLifecycleStatus status,
        int concurrencyVersion,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? deactivatedAtUtc,
        DateTimeOffset? removedAtUtc,
        IEnumerable<RegisteredManifestVersion> versions)
    {
        var orderedVersions = versions
            .OrderBy(static item => item.SemanticVersion)
            .ToList();

        if (orderedVersions.Count == 0)
        {
            throw new ManifestDomainException("A manifest registration must contain at least one immutable version.");
        }

        Id = id;
        ManifestId = manifestId;
        OwnerScope = ownerScope;
        Status = status;
        ConcurrencyVersion = concurrencyVersion;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        DeactivatedAtUtc = deactivatedAtUtc;
        RemovedAtUtc = removedAtUtc;
        _versions = orderedVersions;
    }

    /// <summary>
    /// Gets the internal unique identifier of this registration.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the stable, unique manifest identifier within <see cref="OwnerScope"/>.
    /// </summary>
    public string ManifestId { get; }

    /// <summary>
    /// Gets the tenant or owner scope that owns this manifest registration.
    /// </summary>
    public string OwnerScope { get; }

    /// <summary>
    /// Gets the current lifecycle status of the manifest registration.
    /// </summary>
    public ManifestLifecycleStatus Status { get; private set; }

    /// <summary>
    /// Gets the optimistic concurrency version counter incremented on every state change.
    /// </summary>
    public int ConcurrencyVersion { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the manifest was first registered.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when the manifest was most recently updated.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the manifest was deactivated, if applicable.
    /// </summary>
    public DateTimeOffset? DeactivatedAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the manifest was removed from active visibility, if applicable.
    /// </summary>
    public DateTimeOffset? RemovedAtUtc { get; private set; }

    /// <summary>
    /// Gets the immutable version history ordered by ascending SemVer 2.0.0 precedence.
    /// </summary>
    public IReadOnlyList<RegisteredManifestVersion> Versions => _versions;

    /// <summary>
    /// Gets the latest immutable registered version of the manifest.
    /// </summary>
    public RegisteredManifestVersion LatestVersion => _versions[^1];

    /// <summary>
    /// Gets the current SemVer 2.0.0 version string from <see cref="LatestVersion"/>.
    /// </summary>
    public string CurrentVersion => LatestVersion.Version;

    /// <summary>
    /// Gets the schema version declared by <see cref="LatestVersion"/>.
    /// </summary>
    public string SchemaVersion => LatestVersion.SchemaVersion;

    /// <summary>
    /// Gets the display name declared by <see cref="LatestVersion"/>.
    /// </summary>
    public string DisplayName => LatestVersion.DisplayName;

    /// <summary>
    /// Gets the description declared by <see cref="LatestVersion"/>.
    /// </summary>
    public string Description => LatestVersion.Description;

    /// <summary>
    /// Gets the publisher declared by <see cref="LatestVersion"/>.
    /// </summary>
    public string Publisher => LatestVersion.Publisher;

    /// <summary>
    /// Creates a new active custom action manifest registration with its initial immutable version.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="ownerScope">The ownership/tenant scope.</param>
    /// <param name="version">The strict SemVer 2.0.0 version.</param>
    /// <param name="schemaVersion">The custom manifest schema version.</param>
    /// <param name="format">The custom manifest format identifier.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="description">The description.</param>
    /// <param name="publisher">The publisher.</param>
    /// <param name="license">Optional license.</param>
    /// <param name="homepageUrl">Optional homepage URL.</param>
    /// <param name="package">The package metadata.</param>
    /// <param name="compatibility">The compatibility metadata.</param>
    /// <param name="dependencies">The declared dependencies.</param>
    /// <param name="actions">The declared actions.</param>
    /// <param name="deprecation">Optional deprecation metadata.</param>
    /// <param name="rawManifestJson">The original validated JSON document.</param>
    /// <param name="validatedByRootManifestVersion">The public root manifest version used during validation.</param>
    /// <param name="utcNow">The current UTC timestamp.</param>
    /// <param name="actor">The actor performing registration.</param>
    /// <returns>The created <see cref="CustomActionManifestRegistration"/>.</returns>
    public static CustomActionManifestRegistration Create(
        string manifestId,
        string ownerScope,
        string version,
        string schemaVersion,
        string format,
        string displayName,
        string description,
        string publisher,
        string? license,
        string? homepageUrl,
        ManifestPackageMetadata package,
        ManifestCompatibilityMetadata compatibility,
        IReadOnlyList<ManifestDependencyMetadata> dependencies,
        IReadOnlyList<ManifestActionDescriptor> actions,
        ManifestDeprecationMetadata? deprecation,
        string rawManifestJson,
        string validatedByRootManifestVersion,
        DateTimeOffset utcNow,
        string actor)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            throw new ManifestDomainException("Manifest identifier is required.");
        }

        if (string.IsNullOrWhiteSpace(ownerScope))
        {
            throw new ManifestDomainException("Manifest owner scope is required.");
        }

        var registrationId = Guid.NewGuid();
        var normalizedManifestId = NormalizeManifestId(manifestId);
        var normalizedOwner = NormalizeOwnerScope(ownerScope);

        var initialVersion = new RegisteredManifestVersion(
            Guid.NewGuid(),
            registrationId,
            normalizedManifestId,
            version,
            schemaVersion,
            format,
            displayName,
            description,
            publisher,
            license,
            homepageUrl,
            package,
            compatibility,
            dependencies,
            actions,
            deprecation,
            rawManifestJson,
            validatedByRootManifestVersion,
            utcNow,
            actor);

        return new CustomActionManifestRegistration(
            registrationId,
            normalizedManifestId,
            normalizedOwner,
            ManifestLifecycleStatus.Active,
            concurrencyVersion: 1,
            createdAtUtc: utcNow,
            updatedAtUtc: utcNow,
            deactivatedAtUtc: null,
            removedAtUtc: null,
            [initialVersion]);
    }

    /// <summary>
    /// Rehydrates an existing registration aggregate from persistence.
    /// </summary>
    /// <param name="id">The registration identifier.</param>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="ownerScope">The ownership scope.</param>
    /// <param name="status">The persisted lifecycle status.</param>
    /// <param name="concurrencyVersion">The persisted concurrency version.</param>
    /// <param name="createdAtUtc">The creation timestamp.</param>
    /// <param name="updatedAtUtc">The last update timestamp.</param>
    /// <param name="deactivatedAtUtc">The deactivation timestamp, if any.</param>
    /// <param name="removedAtUtc">The removal timestamp, if any.</param>
    /// <param name="versions">The persisted immutable versions.</param>
    /// <returns>The rehydrated <see cref="CustomActionManifestRegistration"/>.</returns>
    public static CustomActionManifestRegistration Rehydrate(
        Guid id,
        string manifestId,
        string ownerScope,
        ManifestLifecycleStatus status,
        int concurrencyVersion,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? deactivatedAtUtc,
        DateTimeOffset? removedAtUtc,
        IEnumerable<RegisteredManifestVersion> versions)
    {
        return new CustomActionManifestRegistration(
            id,
            NormalizeManifestId(manifestId),
            NormalizeOwnerScope(ownerScope),
            status,
            concurrencyVersion,
            createdAtUtc,
            updatedAtUtc,
            deactivatedAtUtc,
            removedAtUtc,
            versions);
    }

    /// <summary>
    /// Registers a new strictly higher immutable version under the existing manifest identity without altering deactivation status.
    /// </summary>
    /// <param name="manifestId">The manifest identifier declared in the submitted document.</param>
    /// <param name="version">The strict SemVer 2.0.0 version string.</param>
    /// <param name="schemaVersion">The custom manifest schema version.</param>
    /// <param name="format">The custom manifest format identifier.</param>
    /// <param name="displayName">The display name.</param>
    /// <param name="description">The description.</param>
    /// <param name="publisher">The publisher.</param>
    /// <param name="license">Optional license.</param>
    /// <param name="homepageUrl">Optional homepage URL.</param>
    /// <param name="package">The package metadata.</param>
    /// <param name="compatibility">The compatibility metadata.</param>
    /// <param name="dependencies">The declared dependencies.</param>
    /// <param name="actions">The declared actions.</param>
    /// <param name="deprecation">Optional deprecation metadata.</param>
    /// <param name="rawManifestJson">The original validated JSON document.</param>
    /// <param name="validatedByRootManifestVersion">The public root manifest version used during validation.</param>
    /// <param name="utcNow">The current UTC timestamp.</param>
    /// <param name="actor">The actor registering the new version.</param>
    /// <returns>The newly created immutable <see cref="RegisteredManifestVersion"/>.</returns>
    public RegisteredManifestVersion RegisterNewVersion(
        string manifestId,
        string version,
        string schemaVersion,
        string format,
        string displayName,
        string description,
        string publisher,
        string? license,
        string? homepageUrl,
        ManifestPackageMetadata package,
        ManifestCompatibilityMetadata compatibility,
        IReadOnlyList<ManifestDependencyMetadata> dependencies,
        IReadOnlyList<ManifestActionDescriptor> actions,
        ManifestDeprecationMetadata? deprecation,
        string rawManifestJson,
        string validatedByRootManifestVersion,
        DateTimeOffset utcNow,
        string actor)
    {
        if (Status == ManifestLifecycleStatus.Removed)
        {
            throw new ManifestDomainException(
                $"Manifest '{ManifestId}' has been removed and cannot accept new versions.");
        }

        var normalizedId = NormalizeManifestId(manifestId);
        if (!string.Equals(normalizedId, ManifestId, StringComparison.Ordinal))
        {
            throw new ManifestDomainException(
                $"Submitted manifestId '{normalizedId}' does not match target manifest '{ManifestId}'.");
        }

        var candidateVersion = SemanticVersion.Parse(version);
        if (_versions.Any(existing =>
            string.Equals(existing.Version, candidateVersion.Raw, StringComparison.Ordinal) ||
            existing.SemanticVersion.CompareTo(candidateVersion) == 0))
        {
            throw new ManifestDomainException(
                $"Version '{candidateVersion.Raw}' is already registered for manifest '{ManifestId}'.");
        }

        if (candidateVersion <= LatestVersion.SemanticVersion)
        {
            throw new ManifestDomainException(
                $"Version '{candidateVersion.Raw}' is not greater than current version '{LatestVersion.Version}'. Downgrades and non-monotonic updates are prohibited.");
        }

        var newVersion = new RegisteredManifestVersion(
            Guid.NewGuid(),
            Id,
            ManifestId,
            candidateVersion.Raw,
            schemaVersion,
            format,
            displayName,
            description,
            publisher,
            license,
            homepageUrl,
            package,
            compatibility,
            dependencies,
            actions,
            deprecation,
            rawManifestJson,
            validatedByRootManifestVersion,
            utcNow,
            actor);

        _versions.Add(newVersion);
        UpdatedAtUtc = utcNow;
        ConcurrencyVersion++;

        // Intentionally preserve Status (a Deactivated manifest must not be implicitly reactivated by an update).
        return newVersion;
    }

    /// <summary>
    /// Transitions an active manifest registration to the <see cref="ManifestLifecycleStatus.Deactivated"/> state.
    /// </summary>
    /// <param name="utcNow">The current UTC timestamp.</param>
    public void Deactivate(DateTimeOffset utcNow)
    {
        if (Status == ManifestLifecycleStatus.Removed)
        {
            throw new ManifestDomainException($"Manifest '{ManifestId}' has already been removed.");
        }

        if (Status == ManifestLifecycleStatus.Deactivated)
        {
            throw new ManifestDomainException($"Manifest '{ManifestId}' is already deactivated.");
        }

        Status = ManifestLifecycleStatus.Deactivated;
        DeactivatedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        ConcurrencyVersion++;
    }

    /// <summary>
    /// Removes the manifest from active registry visibility while preserving all immutable versions and audit history.
    /// </summary>
    /// <param name="utcNow">The current UTC timestamp.</param>
    public void Remove(DateTimeOffset utcNow)
    {
        if (Status == ManifestLifecycleStatus.Removed)
        {
            throw new ManifestDomainException($"Manifest '{ManifestId}' has already been removed.");
        }

        Status = ManifestLifecycleStatus.Removed;
        RemovedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        ConcurrencyVersion++;
    }

    /// <summary>
    /// Normalizes a manifest identifier to trimmed lowercase.
    /// </summary>
    /// <param name="manifestId">The raw manifest identifier.</param>
    /// <returns>The normalized manifest identifier.</returns>
    public static string NormalizeManifestId(string manifestId)
    {
        ArgumentNullException.ThrowIfNull(manifestId);
        return manifestId.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Normalizes an owner/tenant scope identifier to trimmed lowercase.
    /// </summary>
    /// <param name="ownerScope">The raw owner scope.</param>
    /// <returns>The normalized owner scope.</returns>
    public static string NormalizeOwnerScope(string ownerScope)
    {
        ArgumentNullException.ThrowIfNull(ownerScope);
        return ownerScope.Trim().ToLowerInvariant();
    }
}
