using System.IO.Compression;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Default implementation of the unified automation package service.
/// Coordinates validation, building, inspection, and extraction.
/// </summary>
public sealed class AutomationPackageService : IAutomationPackageService
{
    private readonly IAutomationPackageValidator _validator;
    private readonly IAutomationPackageBuilder _builder;
    private readonly IAutomationPackageReader _reader;
    private readonly IAutomationPackageExtractor _extractor;

    public AutomationPackageService(
        IAutomationPackageValidator? validator = null,
        IAutomationPackageBuilder? builder = null,
        IAutomationPackageReader? reader = null,
        IAutomationPackageExtractor? extractor = null)
    {
        _validator = validator ?? new AutomationPackageValidator();
        _builder = builder ?? new AutomationPackageBuilder(_validator);
        _reader = reader ?? new AutomationPackageReader();
        _extractor = extractor ?? new AutomationPackageExtractor(_validator);
    }

    public Task<PackageValidationResult> ValidateArchiveAsync(
        string archivePath,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateArchiveAsync(archivePath, options, cancellationToken);

    public Task<PackageValidationResult> ValidateArchiveAsync(
        Stream archiveStream,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateArchiveAsync(archiveStream, options, cancellationToken);

    public Task<PackageValidationResult> ValidateWorkspaceAsync(
        string workspaceDirectory,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateWorkspaceAsync(workspaceDirectory, options, cancellationToken);

    public Task<PackageValidationResult> ValidateManifestAsync(
        string indexJsonContent,
        ManifestValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateManifestAsync(indexJsonContent, options, cancellationToken);

    public Task<PackageValidationResult> ValidateScriptAsync(
        string scriptJsonContent,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateScriptAsync(scriptJsonContent, options, cancellationToken);

    public Task<PackageValidationResult> ValidateGraphAsync(
        string graphJsonContent,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _validator.ValidateGraphAsync(graphJsonContent, options, cancellationToken);

    public async Task<(AutomationScriptDocument? Script, PackageValidationResult Diagnostics)> LoadScriptFromArchiveAsync(
        string archivePath,
        string scriptRelativePath,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptRelativePath);
        options ??= new ScriptValidationOptions { SourcePath = scriptRelativePath };

        var diagnostics = new PackageValidationResult();

        if (!PackagePathHelper.ValidateAndNormalizePath(scriptRelativePath, out var normalizedPath, out var pathDiags))
        {
            foreach (var d in pathDiags) diagnostics.AddDiagnostic(d);
            return (null, diagnostics);
        }

        if (!File.Exists(archivePath))
        {
            diagnostics.AddError(DiagnosticCodes.ArchiveNotFound, $"Archive not found at '{archivePath}'.", archivePath);
            return (null, diagnostics);
        }

        using var zip = ZipFile.OpenRead(archivePath);
        var entry = zip.GetEntry(normalizedPath!);
        if (entry == null)
        {
            diagnostics.AddError(DiagnosticCodes.EntrypointNotFound, $"Script '{normalizedPath}' was not found in the archive.", normalizedPath!);
            return (null, diagnostics);
        }

        using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        string json = await reader.ReadToEndAsync(cancellationToken);

        var validator = new AutomationScriptValidator();
        var validation = validator.Validate(json, options);
        foreach (var d in validation.Diagnostics) diagnostics.AddDiagnostic(d);

        if (!validation.IsValid)
        {
            return (null, diagnostics);
        }

        var script = AutomationScriptSerializer.Deserialize(json);
        return (script, diagnostics);
    }

    public async Task<(AutomationScriptDocument? Script, PackageValidationResult Diagnostics)> LoadScriptFromWorkspaceAsync(
        string workspaceDirectory,
        string scriptRelativePath,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptRelativePath);
        options ??= new ScriptValidationOptions { SourcePath = scriptRelativePath };

        var diagnostics = new PackageValidationResult();

        if (!PackagePathHelper.ValidateAndNormalizePath(scriptRelativePath, out var normalizedPath, out var pathDiags))
        {
            foreach (var d in pathDiags) diagnostics.AddDiagnostic(d);
            return (null, diagnostics);
        }

        string fullPath = Path.Combine(workspaceDirectory, normalizedPath!);
        if (!File.Exists(fullPath))
        {
            diagnostics.AddError(DiagnosticCodes.EntrypointNotFound, $"Script '{normalizedPath}' was not found in workspace at '{fullPath}'.", normalizedPath!);
            return (null, diagnostics);
        }

        string json = await File.ReadAllTextAsync(fullPath, cancellationToken);
        var validator = new AutomationScriptValidator();
        var validation = validator.Validate(json, options);
        foreach (var d in validation.Diagnostics) diagnostics.AddDiagnostic(d);

        if (!validation.IsValid)
        {
            return (null, diagnostics);
        }

        var script = AutomationScriptSerializer.Deserialize(json);
        return (script, diagnostics);
    }

    public async Task<(AutomationGraphDocument? Graph, PackageValidationResult Diagnostics)> LoadGraphFromArchiveAsync(
        string archivePath,
        string graphRelativePath,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(graphRelativePath);
        options ??= new GraphValidationOptions { SourcePath = graphRelativePath };

        var diagnostics = new PackageValidationResult();

        if (!PackagePathHelper.ValidateAndNormalizePath(graphRelativePath, out var normalizedPath, out var pathDiags))
        {
            foreach (var d in pathDiags) diagnostics.AddDiagnostic(d);
            return (null, diagnostics);
        }

        if (!File.Exists(archivePath))
        {
            diagnostics.AddError(DiagnosticCodes.ArchiveNotFound, $"Archive not found at '{archivePath}'.", archivePath);
            return (null, diagnostics);
        }

        using var zip = ZipFile.OpenRead(archivePath);
        var entry = zip.GetEntry(normalizedPath!);
        if (entry == null)
        {
            diagnostics.AddError(DiagnosticCodes.EntrypointNotFound, $"Graph '{normalizedPath}' was not found in the archive.", normalizedPath!);
            return (null, diagnostics);
        }

        using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        string json = await reader.ReadToEndAsync(cancellationToken);

        var validator = new AutomationGraphValidator();
        var validation = validator.Validate(json, options);
        foreach (var d in validation.Diagnostics) diagnostics.AddDiagnostic(d);

        if (!validation.IsValid)
        {
            return (null, diagnostics);
        }

        var graph = AutomationGraphSerializer.Deserialize(json);
        return (graph, diagnostics);
    }

    public async Task<(AutomationGraphDocument? Graph, PackageValidationResult Diagnostics)> LoadGraphFromWorkspaceAsync(
        string workspaceDirectory,
        string graphRelativePath,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(graphRelativePath);
        options ??= new GraphValidationOptions { SourcePath = graphRelativePath };

        var diagnostics = new PackageValidationResult();

        if (!PackagePathHelper.ValidateAndNormalizePath(graphRelativePath, out var normalizedPath, out var pathDiags))
        {
            foreach (var d in pathDiags) diagnostics.AddDiagnostic(d);
            return (null, diagnostics);
        }

        string fullPath = Path.Combine(workspaceDirectory, normalizedPath!);
        if (!File.Exists(fullPath))
        {
            diagnostics.AddError(DiagnosticCodes.EntrypointNotFound, $"Graph '{normalizedPath}' was not found in workspace at '{fullPath}'.", normalizedPath!);
            return (null, diagnostics);
        }

        string json = await File.ReadAllTextAsync(fullPath, cancellationToken);
        var validator = new AutomationGraphValidator();
        var validation = validator.Validate(json, options);
        foreach (var d in validation.Diagnostics) diagnostics.AddDiagnostic(d);

        if (!validation.IsValid)
        {
            return (null, diagnostics);
        }

        var graph = AutomationGraphSerializer.Deserialize(json);
        return (graph, diagnostics);
    }

    public Task BuildFromDirectoryAsync(
        string sourceDirectory,
        string destinationZipPath,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _builder.BuildFromDirectoryAsync(sourceDirectory, destinationZipPath, options, cancellationToken);

    public Task BuildFromDirectoryAsync(
        string sourceDirectory,
        Stream destinationStream,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _builder.BuildFromDirectoryAsync(sourceDirectory, destinationStream, options, cancellationToken);

    public Task<AutomationPackageMetadata> InspectAsync(
        string archivePath,
        CancellationToken cancellationToken = default) =>
        _reader.InspectAsync(archivePath, cancellationToken);

    public Task<AutomationPackageMetadata> InspectAsync(
        Stream archiveStream,
        CancellationToken cancellationToken = default) =>
        _reader.InspectAsync(archiveStream, cancellationToken);

    public Task ExtractAsync(
        string archivePath,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _extractor.ExtractAsync(archivePath, destinationDirectory, options, cancellationToken);

    public Task ExtractAsync(
        Stream archiveStream,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default) =>
        _extractor.ExtractAsync(archiveStream, destinationDirectory, options, cancellationToken);
}

