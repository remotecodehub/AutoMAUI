namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents an immutable, validated version snapshot of a registered custom action manifest.
/// </summary>
public sealed class RegisteredManifestVersion
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RegisteredManifestVersion"/> class.
    /// </summary>
    /// <param name="id">The unique immutable version record identifier.</param>
    /// <param name="registrationId">The owning manifest registration identifier.</param>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="version">The strict SemVer 2.0.0 version string.</param>
    /// <param name="schemaVersion">The custom manifest schema version.</param>
    /// <param name="format">The custom manifest format identifier.</param>
    /// <param name="displayName">The display name declared in this version.</param>
    /// <param name="description">The description declared in this version.</param>
    /// <param name="publisher">The publisher declared in this version.</param>
    /// <param name="license">The optional license identifier.</param>
    /// <param name="homepageUrl">The optional homepage URL metadata.</param>
    /// <param name="package">The declarative package metadata.</param>
    /// <param name="compatibility">The server and platform compatibility metadata.</param>
    /// <param name="dependencies">The declared dependencies.</param>
    /// <param name="actions">The declared actions.</param>
    /// <param name="deprecation">Optional manifest-level deprecation metadata.</param>
    /// <param name="rawManifestJson">The original submitted and validated manifest JSON preserved verbatim.</param>
    /// <param name="validatedByRootManifestVersion">The public root manifest version used during validation.</param>
    /// <param name="registeredAtUtc">The UTC timestamp when this version was registered.</param>
    /// <param name="registeredBy">The actor who registered this version.</param>
    public RegisteredManifestVersion(
        Guid id,
        Guid registrationId,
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
        DateTimeOffset registeredAtUtc,
        string registeredBy)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(compatibility);
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(actions);

        if (id == Guid.Empty)
        {
            throw new ManifestDomainException("Manifest version identifier cannot be empty.");
        }

        if (registrationId == Guid.Empty)
        {
            throw new ManifestDomainException("Manifest registration identifier cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(manifestId))
        {
            throw new ManifestDomainException("Manifest identifier is required.");
        }

        SemanticVersion = SemanticVersion.Parse(version);
        Id = id;
        RegistrationId = registrationId;
        ManifestId = manifestId.Trim();
        Version = SemanticVersion.Raw;
        SchemaVersion = schemaVersion.Trim();
        Format = format.Trim();
        DisplayName = displayName.Trim();
        Description = description.Trim();
        Publisher = publisher.Trim();
        License = string.IsNullOrWhiteSpace(license) ? null : license.Trim();
        HomepageUrl = string.IsNullOrWhiteSpace(homepageUrl) ? null : homepageUrl.Trim();
        Package = package;
        Compatibility = compatibility;
        Dependencies = dependencies.ToArray();
        Actions = actions.ToArray();
        Deprecation = deprecation;
        RawManifestJson = rawManifestJson ?? throw new ArgumentNullException(nameof(rawManifestJson));
        ValidatedByRootManifestVersion = validatedByRootManifestVersion.Trim();
        RegisteredAtUtc = registeredAtUtc;
        RegisteredBy = string.IsNullOrWhiteSpace(registeredBy) ? "system" : registeredBy.Trim();
    }

    /// <summary>
    /// Gets the unique immutable version record identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the owning manifest registration identifier.
    /// </summary>
    public Guid RegistrationId { get; }

    /// <summary>
    /// Gets the stable manifest identifier.
    /// </summary>
    public string ManifestId { get; }

    /// <summary>
    /// Gets the parsed SemVer 2.0.0 version.
    /// </summary>
    public SemanticVersion SemanticVersion { get; }

    /// <summary>
    /// Gets the canonical SemVer 2.0.0 version string.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the custom manifest schema version.
    /// </summary>
    public string SchemaVersion { get; }

    /// <summary>
    /// Gets the custom manifest format identifier.
    /// </summary>
    public string Format { get; }

    /// <summary>
    /// Gets the display name declared in this version.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    /// Gets the description declared in this version.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the publisher declared in this version.
    /// </summary>
    public string Publisher { get; }

    /// <summary>
    /// Gets the optional license identifier.
    /// </summary>
    public string? License { get; }

    /// <summary>
    /// Gets the optional homepage URL metadata.
    /// </summary>
    public string? HomepageUrl { get; }

    /// <summary>
    /// Gets the declarative package metadata.
    /// </summary>
    public ManifestPackageMetadata Package { get; }

    /// <summary>
    /// Gets the server and platform compatibility metadata.
    /// </summary>
    public ManifestCompatibilityMetadata Compatibility { get; }

    /// <summary>
    /// Gets the declared dependencies.
    /// </summary>
    public IReadOnlyList<ManifestDependencyMetadata> Dependencies { get; }

    /// <summary>
    /// Gets the declared actions.
    /// </summary>
    public IReadOnlyList<ManifestActionDescriptor> Actions { get; }

    /// <summary>
    /// Gets optional manifest-level deprecation metadata.
    /// </summary>
    public ManifestDeprecationMetadata? Deprecation { get; }

    /// <summary>
    /// Gets the original validated manifest JSON preserved verbatim for retrieval and audit.
    /// </summary>
    public string RawManifestJson { get; }

    /// <summary>
    /// Gets the public root manifest version used to validate this version.
    /// </summary>
    public string ValidatedByRootManifestVersion { get; }

    /// <summary>
    /// Gets the UTC timestamp when this version was registered.
    /// </summary>
    public DateTimeOffset RegisteredAtUtc { get; }

    /// <summary>
    /// Gets the actor identifier who registered this version.
    /// </summary>
    public string RegisteredBy { get; }
}
