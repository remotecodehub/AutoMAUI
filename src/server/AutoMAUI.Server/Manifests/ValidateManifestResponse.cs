namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO returned by <c>POST /api/v1/manifests/validate</c>.
/// </summary>
/// <param name="IsValid">Whether the submitted custom manifest passed all schema and semantic checks.</param>
/// <param name="SchemaVersionUsed">The custom manifest schema version evaluated, if resolved.</param>
/// <param name="RootManifestVersionUsed">The public root manifest version supplying the validation contract.</param>
/// <param name="SchemaSource">The provenance source of the schema (e.g. EmbeddedFallback, RemoteCached, Fake).</param>
/// <param name="Errors">Structured validation diagnostics (empty when valid).</param>
public sealed record ValidateManifestResponse(
    bool IsValid,
    string? SchemaVersionUsed,
    string? RootManifestVersionUsed,
    string SchemaSource,
    IReadOnlyList<ManifestValidationErrorResponse> Errors);
