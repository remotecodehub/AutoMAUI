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

    /// <summary>
    /// Internal test seam allowing deterministic fault injection immediately before an entry is written to disk.
    /// </summary>
    internal Func<string, Task>? OnBeforeExtractEntryAsync { get; set; }

    /// <summary>
    /// Internal test seam allowing deterministic fault injection immediately after an entry is written to disk.
    /// </summary>
    internal Func<string, Task>? OnAfterExtractEntryAsync { get; set; }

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

        string fullDestDir = GetCanonicalPath(destinationDirectory);
        if (!Directory.Exists(fullDestDir))
        {
            Directory.CreateDirectory(fullDestDir);
        }

        string destinationPrefix = fullDestDir.EndsWith(Path.DirectorySeparatorChar)
            ? fullDestDir
            : fullDestDir + Path.DirectorySeparatorChar;

        var createdFiles = new List<string>();
        var createdDirectories = new List<string>();
        var backedUpFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        string backupDir = Path.Combine(Path.GetTempPath(), "automaui_extract_bak_" + Guid.NewGuid().ToString("N"));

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

                // Path escape check: target must resolve inside destinationDirectory
                if (!targetPath.StartsWith(destinationPrefix, StringComparison.Ordinal) &&
                    !string.Equals(targetPath, fullDestDir, StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException($"Entry '{normalizedPath}' resolves outside the target destination directory.");
                }

                bool isDirectory = PackagePathHelper.IsDirectoryEntry(entry.FullName);
                string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length == 0) continue;

                // Validate and inspect every ancestor between destination root and target
                string currentPath = fullDestDir;
                for (int i = 0; i < segments.Length; i++)
                {
                    string segment = segments[i];
                    bool isLastSegment = (i == segments.Length - 1);
                    currentPath = Path.Combine(currentPath, segment);

                    string fullCurrent = Path.GetFullPath(currentPath);
                    if (!fullCurrent.StartsWith(destinationPrefix, StringComparison.Ordinal) &&
                        !string.Equals(fullCurrent, fullDestDir, StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException($"Path component '{segment}' resolves outside destination directory.");
                    }

                    if (Path.Exists(currentPath))
                    {
                        if (IsReparsePoint(currentPath))
                        {
                            throw new UnauthorizedAccessException($"Path component '{segment}' is a symbolic link or reparse point.");
                        }

                        if (!isLastSegment && File.Exists(currentPath))
                        {
                            throw new InvalidOperationException($"Path component '{segment}' exists as a file and cannot be used as a directory.");
                        }
                    }
                    else
                    {
                        if (!isLastSegment || isDirectory)
                        {
                            Directory.CreateDirectory(currentPath);
                            if (!createdDirectories.Contains(currentPath, StringComparer.Ordinal))
                            {
                                createdDirectories.Add(currentPath);
                            }

                            if (IsReparsePoint(currentPath))
                            {
                                throw new UnauthorizedAccessException($"Directory component '{segment}' was detected as a symbolic link or reparse point.");
                            }
                        }
                    }
                }

                if (isDirectory)
                {
                    continue;
                }

                // File entry leaf processing
                if (File.Exists(targetPath))
                {
                    if (IsReparsePoint(targetPath))
                    {
                        throw new UnauthorizedAccessException($"Destination file '{Path.GetFileName(targetPath)}' is a symbolic link or reparse point.");
                    }

                    if (!options.OverwriteExisting)
                    {
                        throw new InvalidOperationException($"Destination file '{Path.GetFileName(targetPath)}' already exists and OverwriteExisting is false.");
                    }

                    // Preserve preexisting file contents before overwriting
                    if (!backedUpFiles.ContainsKey(targetPath))
                    {
                        if (!Directory.Exists(backupDir))
                        {
                            Directory.CreateDirectory(backupDir);
                        }

                        string backupFile = Path.Combine(backupDir, Guid.NewGuid().ToString("N") + ".bak");
                        File.Copy(targetPath, backupFile, overwrite: true);
                        backedUpFiles[targetPath] = backupFile;
                    }
                }
                else
                {
                    if (Directory.Exists(targetPath))
                    {
                        throw new InvalidOperationException($"Destination path '{Path.GetFileName(targetPath)}' exists as a directory.");
                    }

                    if (!createdFiles.Contains(targetPath, StringComparer.Ordinal))
                    {
                        createdFiles.Add(targetPath);
                    }
                }

                if (OnBeforeExtractEntryAsync != null)
                {
                    await OnBeforeExtractEntryAsync(entry.FullName);
                }

                await using (var entryStream = entry.Open())
                await using (var fileStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
                {
                    await entryStream.CopyToAsync(fileStream, cancellationToken);
                }

                if (OnAfterExtractEntryAsync != null)
                {
                    await OnAfterExtractEntryAsync(entry.FullName);
                }
            }
        }
        catch (Exception ex)
        {
            var rollbackErrors = new List<Exception>();

            // 1. Restore overwritten preexisting files to their original contents
            foreach (var (targetPath, backupPath) in backedUpFiles)
            {
                try
                {
                    if (File.Exists(backupPath))
                    {
                        File.Copy(backupPath, targetPath, overwrite: true);
                    }
                }
                catch (Exception restoreEx)
                {
                    rollbackErrors.Add(restoreEx);
                }
            }

            // 2. Remove files created by this extraction
            foreach (var file in createdFiles)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception delEx)
                {
                    rollbackErrors.Add(delEx);
                }
            }

            // 3. Remove directories created by this extraction if empty (in reverse order)
            foreach (var dir in createdDirectories.OrderByDescending(d => d.Length))
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    {
                        Directory.Delete(dir);
                    }
                }
                catch (Exception delEx)
                {
                    rollbackErrors.Add(delEx);
                }
            }

            // 4. Clean up temporary backup directory
            try
            {
                if (Directory.Exists(backupDir))
                {
                    Directory.Delete(backupDir, recursive: true);
                }
            }
            catch
            {
                // Best effort
            }

            if (rollbackErrors.Count > 0)
            {
                throw new AggregateException(
                    "Extraction failed and rollback could not restore all files.",
                    new[] { ex }.Concat(rollbackErrors));
            }

            throw;
        }
        finally
        {
            try
            {
                if (Directory.Exists(backupDir))
                {
                    Directory.Delete(backupDir, recursive: true);
                }
            }
            catch
            {
                // Best effort
            }
        }
    }

    private static string GetCanonicalPath(string path)
    {
        string fullPath = Path.GetFullPath(path);
        try
        {
            if (Directory.Exists(fullPath))
            {
                var di = new DirectoryInfo(fullPath);
                var target = di.ResolveLinkTarget(returnFinalTarget: true);
                if (target != null)
                {
                    return Path.GetFullPath(target.FullName);
                }
            }
        }
        catch
        {
            // Fall back to fullPath if link target resolution is not supported
        }
        return fullPath;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            if (!Path.Exists(path))
            {
                return false;
            }

            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }

            if (Directory.Exists(path))
            {
                var di = new DirectoryInfo(path);
                if (di.LinkTarget != null)
                {
                    return true;
                }
            }
            else if (File.Exists(path))
            {
                var fi = new FileInfo(path);
                if (fi.LinkTarget != null)
                {
                    return true;
                }
            }

            return false;
        }
        catch
        {
            try
            {
                var di = new DirectoryInfo(path);
                if (di.LinkTarget != null || (di.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
            catch { }

            try
            {
                var fi = new FileInfo(path);
                if (fi.LinkTarget != null || (fi.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
            catch { }

            return false;
        }
    }
}
