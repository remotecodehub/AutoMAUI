namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Represents a validated snapshot of the public root manifest's <c>manifestValidation</c> contract and embedded schema.
/// </summary>
/// <param name="RootManifestVersion">The SemVer version of the root manifest supplying this contract.</param>
/// <param name="CurrentSchemaVersion">The current schema version declared by the validation contract.</param>
/// <param name="SupportedSchemaVersions">The list of supported custom manifest schema versions.</param>
/// <param name="ValidationContractJson">The raw JSON of the <c>manifestValidation</c> object including <c>customActionManifestSchema</c>.</param>
/// <param name="Source">The source from which the snapshot was obtained (e.g. RemoteCached, EmbeddedFallback, LocalFile, Fake).</param>
/// <param name="LoadedAtUtc">The UTC timestamp when this snapshot was loaded.</param>
public sealed record ManifestValidationContractSnapshot(
    string RootManifestVersion,
    string CurrentSchemaVersion,
    IReadOnlyList<string> SupportedSchemaVersions,
    string ValidationContractJson,
    string Source,
    DateTimeOffset LoadedAtUtc);
