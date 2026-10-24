using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Validates automation ZIP packages and workspace directories according to the v0 package contract.
/// </summary>
public interface IAutomationPackageValidator
{
    /// <summary>
    /// Validates an automation package ZIP archive on disk.
    /// </summary>
    Task<PackageValidationResult> ValidateArchiveAsync(
        string archivePath,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates an automation package ZIP stream.
    /// </summary>
    Task<PackageValidationResult> ValidateArchiveAsync(
        Stream archiveStream,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates an uncompressed automation workspace directory.
    /// </summary>
    Task<PackageValidationResult> ValidateWorkspaceAsync(
        string workspaceDirectory,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates an automation manifest (index.json) content string.
    /// </summary>
    Task<PackageValidationResult> ValidateManifestAsync(
        string indexJsonContent,
        ManifestValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates an automation script document content string.
    /// </summary>
    Task<PackageValidationResult> ValidateScriptAsync(
        string scriptJsonContent,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates an automation graph document content string.
    /// </summary>
    Task<PackageValidationResult> ValidateGraphAsync(
        string graphJsonContent,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default);
}

