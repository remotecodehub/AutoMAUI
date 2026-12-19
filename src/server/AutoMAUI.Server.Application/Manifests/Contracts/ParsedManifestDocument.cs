using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Represents a fully validated and parsed custom action manifest document ready for domain registration or update.
/// </summary>
/// <param name="Format">The manifest format identifier.</param>
/// <param name="SchemaVersion">The custom manifest schema version.</param>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The strict SemVer 2.0.0 manifest version.</param>
/// <param name="DisplayName">The human-readable display name.</param>
/// <param name="Description">The manifest description.</param>
/// <param name="Publisher">The publisher name.</param>
/// <param name="License">Optional license identifier.</param>
/// <param name="HomepageUrl">Optional homepage URL metadata.</param>
/// <param name="Package">The parsed package metadata.</param>
/// <param name="Compatibility">The parsed compatibility metadata.</param>
/// <param name="Dependencies">The parsed dependencies.</param>
/// <param name="Actions">The parsed actions.</param>
/// <param name="Deprecation">Optional manifest-level deprecation metadata.</param>
/// <param name="RawManifestJson">The original validated JSON document preserved verbatim.</param>
public sealed record ParsedManifestDocument(
    string Format,
    string SchemaVersion,
    string ManifestId,
    string Version,
    string DisplayName,
    string Description,
    string Publisher,
    string? License,
    string? HomepageUrl,
    ManifestPackageMetadata Package,
    ManifestCompatibilityMetadata Compatibility,
    IReadOnlyList<ManifestDependencyMetadata> Dependencies,
    IReadOnlyList<ManifestActionDescriptor> Actions,
    ManifestDeprecationMetadata? Deprecation,
    string RawManifestJson);
