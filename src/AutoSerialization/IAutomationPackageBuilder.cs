namespace AutoSerialization;

/// <summary>
/// Packages an automation workspace directory into a portable automation ZIP archive.
/// </summary>
public interface IAutomationPackageBuilder
{
    /// <summary>
    /// Builds an automation ZIP archive from a workspace directory and saves it to a file.
    /// </summary>
    Task BuildFromDirectoryAsync(
        string sourceDirectory,
        string destinationZipPath,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds an automation ZIP archive from a workspace directory and writes it to a stream.
    /// </summary>
    Task BuildFromDirectoryAsync(
        string sourceDirectory,
        Stream destinationStream,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default);
}

