namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes a declared dependency of a custom action package manifest.
/// </summary>
/// <param name="Id">The dependency package or runtime identifier.</param>
/// <param name="VersionRange">The required version range expression.</param>
/// <param name="Required">Whether the dependency is mandatory.</param>
public sealed record ManifestDependencyMetadata(
    string Id,
    string VersionRange,
    bool Required);
