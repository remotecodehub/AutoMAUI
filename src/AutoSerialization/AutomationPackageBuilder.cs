using System.IO.Compression;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Packages an automation workspace directory into a portable, deterministic ZIP archive.
/// The workspace root maps directly to the ZIP root without extra enclosing directories.
/// </summary>
public sealed class AutomationPackageBuilder : IAutomationPackageBuilder
{
    private readonly IAutomationPackageValidator _validator;

    public AutomationPackageBuilder(IAutomationPackageValidator? validator = null)
    {
        _validator = validator ?? new AutomationPackageValidator();
    }

    public async Task BuildFromDirectoryAsync(
        string sourceDirectory,
        string destinationZipPath,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationZipPath);
        options ??= new PackageBuildOptions();

        string? destinationDir = Path.GetDirectoryName(destinationZipPath);
        if (!string.IsNullOrEmpty(destinationDir) && !Directory.Exists(destinationDir))
        {
            Directory.CreateDirectory(destinationDir);
        }

        bool success = false;
        try
        {
            await using (var fileStream = new FileStream(
                destinationZipPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                4096,
                useAsync: true))
            {
                await BuildFromDirectoryAsync(sourceDirectory, fileStream, options, cancellationToken);
            }

            success = true;
        }
        finally
        {
            if (!success && File.Exists(destinationZipPath))
            {
                try
                {
                    File.Delete(destinationZipPath);
                }
                catch
                {
                    // Suppress cleanup exception to preserve original error
                }
            }
        }
    }

    public async Task BuildFromDirectoryAsync(
        string sourceDirectory,
        Stream destinationStream,
        PackageBuildOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentNullException.ThrowIfNull(destinationStream);
        options ??= new PackageBuildOptions();

        if (!Directory.Exists(sourceDirectory))
        {
            throw new DirectoryNotFoundException($"Source workspace directory '{sourceDirectory}' does not exist.");
        }

        if (options.ValidateBeforeBuilding)
        {
            var validation = await _validator.ValidateWorkspaceAsync(sourceDirectory, null, cancellationToken);
            if (!validation.IsValid)
            {
                throw new PackageValidationException("Source workspace directory failed pre-packaging validation.", validation);
            }
        }

        // Collect all eligible files from sourceDirectory
        var sourceDirInfo = new DirectoryInfo(sourceDirectory);
        var filesToPackage = CollectFiles(sourceDirInfo, sourceDirInfo.FullName, options);

        if (options.Deterministic)
        {
            filesToPackage = filesToPackage
                .OrderBy(f => f.RelativePath, StringComparer.Ordinal)
                .ToList();
        }

        var entryTimestamp = options.Deterministic
            ? (options.DeterministicTimestamp ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))
            : DateTimeOffset.UtcNow;

        using (var archive = new ZipArchive(destinationStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var item in filesToPackage)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var entry = archive.CreateEntry(item.RelativePath, options.CompressionLevel);
                entry.LastWriteTime = entryTimestamp;

                await using var entryStream = entry.Open();
                await using var sourceFileStream = new FileStream(
                    item.FullPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    4096,
                    useAsync: true);

                await sourceFileStream.CopyToAsync(entryStream, cancellationToken);
                await entryStream.FlushAsync(cancellationToken);
            }
        }

        await destinationStream.FlushAsync(cancellationToken);
    }

    private static List<(string FullPath, string RelativePath)> CollectFiles(
        DirectoryInfo currentDir,
        string rootFullPath,
        PackageBuildOptions options)
    {
        var result = new List<(string FullPath, string RelativePath)>();

        // Check if current directory name matches excluded patterns
        if (options.ExcludedPatterns.Contains(currentDir.Name))
        {
            return result;
        }

        foreach (var file in currentDir.GetFiles())
        {
            if (options.ExcludedPatterns.Contains(file.Name))
            {
                continue;
            }

            string relativePath = Path.GetRelativePath(rootFullPath, file.FullName).Replace('\\', '/');
            result.Add((file.FullName, relativePath));
        }

        foreach (var subDir in currentDir.GetDirectories())
        {
            if (options.ExcludedPatterns.Contains(subDir.Name))
            {
                continue;
            }

            result.AddRange(CollectFiles(subDir, rootFullPath, options));
        }

        return result;
    }
}

