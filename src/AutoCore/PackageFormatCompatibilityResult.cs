namespace AutoCore;

/// <summary>
/// Structured result of evaluating the compatibility of an automation package format version against consumer capabilities.
/// </summary>
public sealed record PackageFormatCompatibilityResult
{
    /// <summary>
    /// Compatibility classification status.
    /// </summary>
    public required PackageFormatCompatibilityStatus Status { get; init; }

    /// <summary>
    /// Raw format version string declared by the manifest or producer.
    /// </summary>
    public required string? DeclaredVersion { get; init; }

    /// <summary>
    /// Numeric parsed version representation, if successfully parsed.
    /// </summary>
    public PackageFormatVersionNumber? ParsedVersion { get; init; }

    /// <summary>
    /// Indicates whether the format version is directly supported and compatible.
    /// </summary>
    public required bool IsCompatible { get; init; }

    /// <summary>
    /// Actionable human-readable explanation of the compatibility result.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// Structured diagnostic associated with this compatibility evaluation, if not compatible.
    /// </summary>
    public PackageDiagnostic? Diagnostic { get; init; }

    /// <summary>
    /// Whether an explicit migration is registered and available for this version.
    /// </summary>
    public bool CanMigrate { get; init; }

    /// <summary>
    /// The target version for migration, if an applicable migrator exists.
    /// </summary>
    public string? MigrationTargetVersion { get; init; }
}

