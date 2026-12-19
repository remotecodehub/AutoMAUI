namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Command to validate and register a new immutable version under an existing manifest identity.
/// </summary>
/// <param name="ManifestId">The target registered manifest identifier.</param>
/// <param name="RawManifestJson">The raw UTF-8 JSON manifest payload for the new version.</param>
/// <param name="ExpectedConcurrencyVersion">Optional expected concurrency token for optimistic concurrency checks.</param>
public sealed record UpdateManifestCommand(
    string ManifestId,
    string RawManifestJson,
    int? ExpectedConcurrencyVersion = null);
