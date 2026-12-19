namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO summarizing an immutable version entry in a manifest's version history.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The SemVer 2.0.0 version string.</param>
/// <param name="SchemaVersion">The custom manifest schema version.</param>
/// <param name="ValidatedByRootManifestVersion">The public root manifest version used to validate this version.</param>
/// <param name="PackageId">The declared package identifier.</param>
/// <param name="PackageVersion">The declared package version.</param>
/// <param name="DistributionType">The package distribution type.</param>
/// <param name="ActionCount">The number of actions declared in this version.</param>
/// <param name="RegisteredAtUtc">The UTC timestamp when this version was registered.</param>
/// <param name="RegisteredBy">The actor who registered this version.</param>
public sealed record ManifestVersionSummaryResponse(
    string ManifestId,
    string Version,
    string SchemaVersion,
    string ValidatedByRootManifestVersion,
    string PackageId,
    string PackageVersion,
    string DistributionType,
    int ActionCount,
    DateTimeOffset RegisteredAtUtc,
    string RegisteredBy);
