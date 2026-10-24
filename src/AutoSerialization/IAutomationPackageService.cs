namespace AutoSerialization;

/// <summary>
/// Unified service contract providing package validation, building, inspection, and safe extraction.
/// </summary>
public interface IAutomationPackageService :
    IAutomationPackageValidator,
    IAutomationPackageBuilder,
    IAutomationPackageReader,
    IAutomationPackageExtractor
{
    /// <summary>
    /// Resolves, validates, and loads an automation script document from a package archive.
    /// </summary>
    Task<(AutomationScriptDocument? Script, AutoCore.PackageValidationResult Diagnostics)> LoadScriptFromArchiveAsync(
        string archivePath,
        string scriptRelativePath,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves, validates, and loads an automation script document from an uncompressed workspace directory.
    /// </summary>
    Task<(AutomationScriptDocument? Script, AutoCore.PackageValidationResult Diagnostics)> LoadScriptFromWorkspaceAsync(
        string workspaceDirectory,
        string scriptRelativePath,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves, validates, and loads an automation graph document from a package archive.
    /// </summary>
    Task<(AutomationGraphDocument? Graph, AutoCore.PackageValidationResult Diagnostics)> LoadGraphFromArchiveAsync(
        string archivePath,
        string graphRelativePath,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves, validates, and loads an automation graph document from an uncompressed workspace directory.
    /// </summary>
    Task<(AutomationGraphDocument? Graph, AutoCore.PackageValidationResult Diagnostics)> LoadGraphFromWorkspaceAsync(
        string workspaceDirectory,
        string graphRelativePath,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default);
}

