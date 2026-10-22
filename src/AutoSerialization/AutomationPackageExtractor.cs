using System.IO.Compression;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Safely extracts an automation package archive to a destination directory, enforcing path and traversal protections.
/// Pre-validates the archive before extraction and performs cleanup if extraction fails midway.
/// </summary>
public sealed class AutomationPackageExtractor : IAutomationPackageExtractor
{
    private readonly IAutomationPackageValidator _validator;

    public AutomationPackageExtractor(IAutomationPackageValidator? validator = null)
    {
        _validator = validator ?? new AutomationPackageValidator();
    }

    public async Task ExtractAsync(
        string archivePath,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        options ??= new PackageExtractionOptions();

        if (!File.Exists(archivePath))
        {
            throw new FileNotFoundException($"Package archive was not found at '{archivePath}'.", archivePath);
        }

        await using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        await ExtractAsync(stream, destinationDirectory, options, cancellationToken);
    }

    public async Task ExtractAsync(
        Stream archiveStream,
        string destinationDirectory,
        PackageExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        options ??= new PackageExtractionOptions();

        // 1. Pre-validation: do not extract unless archive passes full validation
        long initialStreamPosition = archiveStream.CanSeek ? archiveStream.Position : 0;
        var validation = await _validator.ValidateArchiveAsync(archiveStream, options.ValidationOptions, cancellationToken);

        if (!validation.IsValid)
        {
            throw new PackageValidationException("Package archive failed validation and cannot be extracted safely.", validation);
        }

        if (archiveStream.CanSeek)
        {
            archiveStream.Position = initialStreamPosition;
        }

        string fullDestDir = Path.GetFullPath(destinationDirectory);
        if (!Directory.Exists(fullDestDir))
        {
            Directory.CreateDirectory(fullDestDir);
        }

        var createdFiles = new List<string>();
        var createdDirectories = new List<string>();

        try
        {
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!PackagePathHelper.ValidateAndNormalizePath(entry.FullName, out var normalizedPath, out _))
                {
                    throw new InvalidOperationException($"Cannot extract invalid entry '{entry.FullName}'.");
                }

                if (normalizedPath == null) continue;

                string targetPath = Path.GetFullPath(Path.Combine(fullDestDir, normalizedPath));

                // Path escape check: target must be inside destinationDirectory
                string destinationPrefix = fullDestDir.EndsWith(Path.DirectorySeparatorChar)
                    ? fullDestDir
                    : fullDestDir + Path.DirectorySeparatorChar;

                if (!targetPath.StartsWith(destinationPrefix, StringComparison.Ordinal) &&
                    !string.Equals(targetPath, fullDestDir, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException($"Entry '{normalizedPath}' resolves to '{targetPath}' which escapes target directory '{fullDestDir}'.");
                }

                bool isDirectory = PackagePathHelper.IsDirectoryEntry(entry.FullName);

                if (isDirectory)
                {
                    if (!Directory.Exists(targetPath))
                    {
                        Directory.CreateDirectory(targetPath);
                        createdDirectories.Add(targetPath);
                    }
                    continue;
                }

                string? parentDir = Path.GetDirectoryName(targetPath);
                if (parentDir != null && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                    createdDirectories.Add(parentDir);
                }

                // Check symlink / reparse point redirection
                if (parentDir != null && IsReparsePoint(parentDir))
                {
                    throw new UnauthorizedAccessException($"Target parent directory '{parentDir}' is a reparse point or symbolic link.");
                }

                if (File.Exists(targetPath))
                {
                    if (!options.OverwriteExisting)
                    {
                        throw new InvalidOperationException($"Destination file '{targetPath}' already exists and OverwriteExisting is false.");
                    }

                    if (IsReparsePoint(targetPath))
                    {
                        throw new UnauthorizedAccessException($"Destination file '{targetPath}' is a symbolic link or reparse point.");
                    }
                }

                await using (var entryStream = entry.Open())
                await using (var fileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await entryStream.CopyToAsync(fileStream, cancellationToken);
                }

                createdFiles.Add(targetPath);
            }
        }
        catch
        {
            // Clean up partially extracted files on failure
            foreach (var file in createdFiles)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                catch
                {
                    // Ignore deletion errors during rollback
                }
            }

            foreach (var dir in createdDirectories.OrderByDescending(d => d.Length))
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    {
                        Directory.Delete(dir);
                    }
                }
                catch
                {
                    // Ignore deletion errors during rollback
                }
            }

            throw;
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (Directory.Exists(path))
            {
                return new DirectoryInfo(path).LinkTarget != null;
            }

            if (File.Exists(path))
            {
                return new FileInfo(path).LinkTarget != null;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }
}

