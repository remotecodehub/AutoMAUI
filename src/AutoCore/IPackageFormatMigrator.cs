namespace AutoCore;

/// <summary>
/// Result of an explicit, non-destructive automation package format migration.
/// </summary>
public sealed class PackageMigrationResult
{
    /// <summary>
    /// Indicates whether the migration completed successfully.
    /// </summary>
    public bool Success { get; }

    /// <summary>
    /// The migrated manifest index.json text content, if migration succeeded.
    /// </summary>
    public string? MigratedIndexJson { get; }

    /// <summary>
    /// The source format version migrated from.
    /// </summary>
    public string? SourceVersion { get; }

    /// <summary>
    /// The target format version migrated to.
    /// </summary>
    public string? TargetVersion { get; }

    /// <summary>
    /// Diagnostics produced during migration, including any failure reasons.
    /// </summary>
    public IReadOnlyList<PackageDiagnostic> Diagnostics { get; }

    public static PackageMigrationResult Succeeded(string sourceVersion, string targetVersion, string migratedIndexJson) =>
        new(true, migratedIndexJson, sourceVersion, targetVersion, Array.Empty<PackageDiagnostic>());

    public static PackageMigrationResult Failed(string sourceVersion, string targetVersion, IEnumerable<PackageDiagnostic> diagnostics) =>
        new(false, null, sourceVersion, targetVersion, diagnostics);

    public static PackageMigrationResult Failed(string sourceVersion, string targetVersion, string code, string message, string? path = null) =>
        new(false, null, sourceVersion, targetVersion, new[] { new PackageDiagnostic(code, message, DiagnosticSeverity.Error, path) });

    private PackageMigrationResult(
        bool success,
        string? migratedIndexJson,
        string? sourceVersion,
        string? targetVersion,
        IEnumerable<PackageDiagnostic> diagnostics)
    {
        Success = success;
        MigratedIndexJson = migratedIndexJson;
        SourceVersion = sourceVersion;
        TargetVersion = targetVersion;
        Diagnostics = diagnostics?.ToList() ?? new List<PackageDiagnostic>();
    }
}

/// <summary>
/// Minimal extension contract for future explicit transformations between automation format versions.
/// Migrations are explicit, deterministic, and non-destructive.
/// </summary>
public interface IPackageFormatMigrator
{
    /// <summary>
    /// Source format version accepted by this migrator.
    /// </summary>
    string SourceVersion { get; }

    /// <summary>
    /// Target format version produced by this migrator.
    /// </summary>
    string TargetVersion { get; }

    /// <summary>
    /// Checks whether this migrator can migrate from the specified source version to target version.
    /// </summary>
    bool CanMigrate(string? sourceVersion, string? targetVersion);

    /// <summary>
    /// Migrates the raw index.json manifest content. Does not destructively modify disk archives.
    /// </summary>
    PackageMigrationResult Migrate(string sourceIndexJson);
}

