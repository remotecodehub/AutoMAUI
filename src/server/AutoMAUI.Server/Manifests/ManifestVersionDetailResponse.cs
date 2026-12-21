namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO representing a specific immutable version of a registered custom manifest,
/// including its normalized metadata and original validated manifest JSON.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The SemVer 2.0.0 version string.</param>
/// <param name="SchemaVersion">The custom manifest schema version.</param>
/// <param name="Format">The manifest format identifier.</param>
/// <param name="ValidatedByRootManifestVersion">The public root manifest version used during validation.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The manifest description.</param>
/// <param name="Publisher">The publisher name.</param>
/// <param name="Package">The declared package metadata.</param>
/// <param name="Actions">The actions declared in this version.</param>
/// <param name="RegisteredAtUtc">The UTC registration timestamp.</param>
/// <param name="RegisteredBy">The actor who registered this version.</param>
/// <param name="RawManifestJson">The original validated manifest JSON preserved verbatim.</param>
public sealed record ManifestVersionDetailResponse(
    string ManifestId,
    string Version,
    string SchemaVersion,
    string Format,
    string ValidatedByRootManifestVersion,
    string DisplayName,
    string Description,
    string Publisher,
    ManifestPackageResponse Package,
    IReadOnlyList<ManifestActionSummaryResponse> Actions,
    DateTimeOffset RegisteredAtUtc,
    string RegisteredBy,
    string RawManifestJson,
    ManifestCompatibilityResponse? Compatibility = null,
    IReadOnlyList<ManifestDependencyResponse>? Dependencies = null,
    string? DeprecationMessage = null);

/// <summary>Server and platform compatibility declared by a registered manifest.</summary>
public sealed record ManifestCompatibilityResponse(string MinServerVersion, string? MaxServerVersion, string? RequiredServerApiVersion, IReadOnlyList<string> SupportedPlatforms);
