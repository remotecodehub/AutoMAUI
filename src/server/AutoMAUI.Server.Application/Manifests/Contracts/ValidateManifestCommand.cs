namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Command to validate a candidate custom action manifest without persisting it.
/// </summary>
/// <param name="RawManifestJson">The raw UTF-8 JSON manifest payload to validate.</param>
public sealed record ValidateManifestCommand(string RawManifestJson);
