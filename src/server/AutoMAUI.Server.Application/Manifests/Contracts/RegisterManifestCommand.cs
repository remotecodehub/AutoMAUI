namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Command to validate and register a new custom action manifest.
/// </summary>
/// <param name="RawManifestJson">The raw UTF-8 JSON manifest payload submitted by the publisher.</param>
public sealed record RegisterManifestCommand(string RawManifestJson);
