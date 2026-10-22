namespace AutoSerialization;

/// <summary>
/// Safely extracts an automation package archive to a destination directory, enforcing path and traversal protections.
/// </summary>
public interface IAutomationPackageExtractor
{
    /// <summary>
    /// Safely extracts an archive file on disk to a target directory.
    /// Pre-validates the archive before writing files.
    /// </summary>
    Task ExtractAsync(
        string archivePath,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely extracts an archive stream to a target directory.
    /// Pre-validates the archive before writing files.
    /// </summary>
    Task ExtractAsync(
        Stream archiveStream,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default);
}

