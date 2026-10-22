namespace AutoSerialization;

/// <summary>
/// Opens and inspects an automation package archive without executing scripts or mutating state.
/// </summary>
public interface IAutomationPackageReader
{
    /// <summary>
    /// Inspects an automation package archive file on disk.
    /// </summary>
    Task<AutomationPackageMetadata> InspectAsync(
        string archivePath,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Inspects an automation package archive stream.
    /// </summary>
    Task<AutomationPackageMetadata> InspectAsync(
        Stream archiveStream,
        CancellationToken cancellationToken = default);
}

