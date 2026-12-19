namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes server and platform compatibility declarations for a custom action manifest.
/// </summary>
/// <param name="MinServerVersion">The minimum compatible AutoMAUI Server SemVer version.</param>
/// <param name="MaxServerVersion">Optional maximum compatible AutoMAUI Server SemVer version.</param>
/// <param name="RequiredServerApiVersion">Optional required server API version (e.g. v1).</param>
/// <param name="SupportedPlatforms">The declared supported host platforms.</param>
public sealed record ManifestCompatibilityMetadata(
    string MinServerVersion,
    string? MaxServerVersion,
    string? RequiredServerApiVersion,
    IReadOnlyList<string> SupportedPlatforms);
