namespace AutoSerialization;

/// <summary>
/// Configurable options for extracting an automation package ZIP into a target directory.
/// </summary>
public sealed class PackageExtractionOptions
{
    /// <summary>
    /// Whether to overwrite existing files at the destination.
    /// Default is false.
    /// </summary>
    public bool OverwriteExisting { get; init; } = false;

    /// <summary>
    /// Validation options applied to the package prior to allowing extraction.
    /// Extraction is never performed on an invalid package.
    /// </summary>
    public PackageValidationOptions ValidationOptions { get; init; } = new();
}

