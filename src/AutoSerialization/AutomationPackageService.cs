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

