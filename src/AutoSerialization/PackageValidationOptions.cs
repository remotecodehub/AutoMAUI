namespace AutoSerialization;

/// <summary>
/// Configurable limits and validation settings for inspecting and validating an automation package.
/// </summary>
public sealed class PackageValidationOptions
{
    /// <summary>
    /// Maximum allowed number of entries inside the ZIP archive.
    /// Default is 10,000.
    /// </summary>
    public int MaxEntryCount { get; init; } = 10_000;

    /// <summary>
    /// Maximum uncompressed size allowed for any single file inside the archive, in bytes.
    /// Default is 100 MB.
    /// </summary>
    public long MaxSingleFileSize { get; init; } = 100 * 1024 * 1024;

    /// <summary>
    /// Maximum total uncompressed size allowed across all entries in the archive, in bytes.
    /// Default is 250 MB.
    /// </summary>
    public long MaxTotalUncompressedSize { get; init; } = 250 * 1024 * 1024;

    /// <summary>
    /// Maximum ratio of uncompressed size to compressed size allowed for decompression.
    /// Default is 100.0 (100:1).
    /// </summary>
    public double MaxDecompressionRatio { get; init; } = 100.0;

    /// <summary>
    /// Minimum uncompressed size in bytes before decompression ratio checks are enforced.
    /// Prevents false positives on tiny files where compression headers dominate.
    /// Default is 10 MB.
    /// </summary>
    public long DecompressionRatioThresholdBytes { get; init; } = 10 * 1024 * 1024;

    /// <summary>
    /// Whether to require index.json at the package root.
    /// Default is true.
    /// </summary>
    public bool RequireIndexJson { get; init; } = true;

    /// <summary>
    /// Whether to validate the formatVersion field in index.json against supported versions.
    /// Default is true.
    /// </summary>
    public bool ValidateFormatVersion { get; init; } = true;

    /// <summary>
    /// Explicit set of supported format versions for this validation run.
    /// If null, defaults to <see cref="AutoCore.PackageFormatVersion.SupportedVersions"/>.
    /// </summary>
    public IReadOnlySet<string>? SupportedVersions { get; init; }

    /// <summary>
    /// Optional format migrators available during validation.
    /// </summary>
    public IReadOnlyList<AutoCore.IPackageFormatMigrator>? Migrators { get; init; }

    /// <summary>
    /// Whether to perform semantic validation of the manifest (index.json) contents.
    /// Default is true.
    /// </summary>
    public bool ValidateManifest { get; init; } = true;

    /// <summary>
    /// Whether package identity ('id' and 'version') is strictly required during package validation.
    /// Default is false to preserve compatibility with minimal container validation.
    /// </summary>
    public bool RequireFullManifest { get; init; } = false;

    /// <summary>
    /// Whether to verify that referenced entrypoint and asset files actually exist in the package archive or workspace.
    /// Default is true.
    /// </summary>
    public bool ValidateReferencedFilesExist { get; init; } = true;

    /// <summary>
    /// Custom options for manifest validation. If null, derived from package validation options.
    /// </summary>
    public ManifestValidationOptions? ManifestOptions { get; init; }

    /// <summary>
    /// Whether to validate and deserialize referenced script documents (.json) when entrypoints specify kind "script".
    /// Default is false to preserve backwards compatibility with minimal container tests that contain dummy/non-JSON script entries.
    /// </summary>
    public bool ValidateScriptDocuments { get; init; } = false;

    /// <summary>
    /// Custom options for script validation when <see cref="ValidateScriptDocuments"/> is enabled.
    /// </summary>
    public ScriptValidationOptions? ScriptOptions { get; init; }

    /// <summary>
    /// Whether to validate and deserialize referenced graph documents (.json) when entrypoints specify kind "graph".
    /// Default is false to preserve backwards compatibility with minimal container tests that contain dummy/non-JSON graph entries.
    /// </summary>
    public bool ValidateGraphDocuments { get; init; } = false;

    /// <summary>
    /// Custom options for graph validation when <see cref="ValidateGraphDocuments"/> is enabled.
    /// </summary>
    public GraphValidationOptions? GraphOptions { get; init; }
}

