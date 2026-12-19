namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents the outcome of validating a custom action manifest against the public manifest contract.
/// </summary>
/// <param name="IsValid">Whether the manifest passed all schema and semantic validation rules.</param>
/// <param name="Errors">Structured diagnostics describing any validation failures.</param>
/// <param name="SchemaVersionUsed">The custom manifest schema version used during validation, if resolved.</param>
/// <param name="RootManifestVersionUsed">The public root manifest version supplying the validation contract, if resolved.</param>
public sealed record ManifestValidationResult(
    bool IsValid,
    IReadOnlyList<ManifestValidationError> Errors,
    string? SchemaVersionUsed = null,
    string? RootManifestVersionUsed = null)
{
    /// <summary>
    /// Creates a valid result recording the schema and root manifest versions applied.
    /// </summary>
    /// <param name="schemaVersionUsed">The custom manifest schema version used.</param>
    /// <param name="rootManifestVersionUsed">The public root manifest version used.</param>
    /// <returns>A valid <see cref="ManifestValidationResult"/>.</returns>
    public static ManifestValidationResult Valid(string schemaVersionUsed, string rootManifestVersionUsed)
    {
        return new ManifestValidationResult(true, [], schemaVersionUsed, rootManifestVersionUsed);
    }

    /// <summary>
    /// Creates an invalid result containing the supplied validation errors.
    /// </summary>
    /// <param name="errors">One or more structured validation errors.</param>
    /// <param name="schemaVersionUsed">The custom manifest schema version used, if known.</param>
    /// <param name="rootManifestVersionUsed">The public root manifest version used, if known.</param>
    /// <returns>An invalid <see cref="ManifestValidationResult"/>.</returns>
    public static ManifestValidationResult Invalid(
        IReadOnlyList<ManifestValidationError> errors,
        string? schemaVersionUsed = null,
        string? rootManifestVersionUsed = null)
    {
        return new ManifestValidationResult(false, errors.ToArray(), schemaVersionUsed, rootManifestVersionUsed);
    }
}
