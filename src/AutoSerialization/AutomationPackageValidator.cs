using System.IO.Compression;
using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Implements structural, safety, manifest, and resource limit validation for automation ZIP packages and workspace directories.
/// </summary>
public sealed class AutomationPackageValidator : IAutomationPackageValidator
{
    public async Task<PackageValidationResult> ValidateArchiveAsync(
        string archivePath,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        options ??= new PackageValidationOptions();

        if (!File.Exists(archivePath))
        {
            return PackageValidationResult.Failure(
                DiagnosticCodes.ArchiveNotFound,
                $"Automation package archive was not found at '{archivePath}'.",
                archivePath);
        }

        var fileInfo = new FileInfo(archivePath);
        if (fileInfo.Length == 0)
        {
            return PackageValidationResult.Failure(
                DiagnosticCodes.ArchiveEmpty,
                $"Automation package archive at '{archivePath}' is empty (0 bytes).",
                archivePath);
        }

        await using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return await ValidateArchiveAsync(stream, options, cancellationToken);
    }

    public async Task<PackageValidationResult> ValidateArchiveAsync(
        Stream archiveStream,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        options ??= new PackageValidationOptions();

        var result = new PackageValidationResult();

        if (!archiveStream.CanRead)
        {
            result.AddError(
                DiagnosticCodes.ArchiveUnreadable,
                "Archive stream is not readable.");
            return result;
        }

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            result.AddError(
                DiagnosticCodes.ArchiveUnreadable,
                $"Archive stream could not be read as a valid ZIP archive: {ex.Message}");
            return result;
        }

        using (archive)
        {
            if (archive.Entries.Count == 0)
            {
                result.AddError(
                    DiagnosticCodes.ArchiveEmpty,
                    "Automation package archive contains no entries.");
                return result;
            }

            if (archive.Entries.Count > options.MaxEntryCount)
            {
                result.AddError(
                    DiagnosticCodes.MaxEntryCountExceeded,
                    $"Archive entry count ({archive.Entries.Count}) exceeds maximum allowed ({options.MaxEntryCount}).");
            }

            long totalUncompressedBytes = 0;
            var seenExactPaths = new HashSet<string>(StringComparer.Ordinal);
            var seenCaseInsensitivePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var filePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directoryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ZipArchiveEntry? rootIndexEntry = null;
            string? nonExactIndexEntryName = null;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // 1. Path safety and normalization
                if (!PackagePathHelper.ValidateAndNormalizePath(entry.FullName, out var normalizedPath, out var pathDiagnostics))
                {
                    foreach (var diag in pathDiagnostics)
                    {
                        result.AddDiagnostic(diag);
                    }
                    continue;
                }

                if (normalizedPath == null) continue;

                bool isDirectory = PackagePathHelper.IsDirectoryEntry(entry.FullName);

                // 2. Duplicate detection
                if (!seenExactPaths.Add(normalizedPath))
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateEntryPath,
                        $"Duplicate entry path '{normalizedPath}' found in archive.",
                        entry.FullName);
                }
                else if (seenCaseInsensitivePaths.TryGetValue(normalizedPath, out var existingOriginal))
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateEntryPath,
                        $"Entry '{entry.FullName}' conflicts with existing entry '{existingOriginal}' differing only in casing.",
                        entry.FullName);
                }
                else
                {
                    seenCaseInsensitivePaths[normalizedPath] = entry.FullName;
                }

                // 3. File vs directory conflict detection
                if (isDirectory)
                {
                    directoryPaths.Add(normalizedPath);
                    if (filePaths.Contains(normalizedPath))
                    {
                        result.AddError(
                            DiagnosticCodes.FileDirectoryConflict,
                            $"Directory entry '{normalizedPath}' conflicts with an existing file entry of the same path.",
                            entry.FullName);
                    }
                }
                else
                {
                    filePaths.Add(normalizedPath);
                    if (directoryPaths.Contains(normalizedPath))
                    {
                        result.AddError(
                            DiagnosticCodes.FileDirectoryConflict,
                            $"File entry '{normalizedPath}' conflicts with an existing directory entry of the same path.",
                            entry.FullName);
                    }

                    // Check parent directory prefixes
                    var parts = normalizedPath.Split('/');
                    if (parts.Length > 1)
                    {
                        string currentPrefix = parts[0];
                        for (int i = 0; i < parts.Length - 1; i++)
                        {
                            if (i > 0) currentPrefix += "/" + parts[i];
                            directoryPaths.Add(currentPrefix);

                            if (filePaths.Contains(currentPrefix))
                            {
                                result.AddError(
                                    DiagnosticCodes.FileDirectoryConflict,
                                    $"File entry '{normalizedPath}' conflicts with existing file '{currentPrefix}' which cannot also be a parent directory.",
                                    entry.FullName);
                            }
                        }
                    }
                }

                // 4. Resource limits: Single file size
                if (entry.Length > options.MaxSingleFileSize)
                {
                    result.AddError(
                        DiagnosticCodes.MaxSingleFileSizeExceeded,
                        $"Entry '{normalizedPath}' uncompressed size ({entry.Length} bytes) exceeds maximum single file limit ({options.MaxSingleFileSize} bytes).",
                        entry.FullName);
                }

                // 5. Total uncompressed size
                totalUncompressedBytes += entry.Length;
                if (totalUncompressedBytes > options.MaxTotalUncompressedSize)
                {
                    result.AddError(
                        DiagnosticCodes.MaxTotalUncompressedSizeExceeded,
                        $"Total uncompressed package size ({totalUncompressedBytes} bytes) exceeds maximum limit ({options.MaxTotalUncompressedSize} bytes).",
                        entry.FullName);
                }

                // 6. Decompression ratio (ZIP bomb defense)
                if (entry.Length > options.DecompressionRatioThresholdBytes && entry.CompressedLength > 0)
                {
                    double ratio = (double)entry.Length / entry.CompressedLength;
                    if (ratio > options.MaxDecompressionRatio)
                    {
                        result.AddError(
                            DiagnosticCodes.MaxDecompressionRatioExceeded,
                            $"Entry '{normalizedPath}' has a suspicious decompression expansion ratio of {ratio:F1}:1 (limit is {options.MaxDecompressionRatio}:1).",
                            entry.FullName);
                    }
                }

                // Check index.json match
                if (string.Equals(normalizedPath, "index.json", StringComparison.Ordinal) && !isDirectory)
                {
                    rootIndexEntry = entry;
                }
                else if (string.Equals(normalizedPath, "index.json", StringComparison.OrdinalIgnoreCase) && !isDirectory)
                {
                    nonExactIndexEntryName = entry.FullName;
                }
            }

            // 7. Validate root index.json manifest
            if (options.RequireIndexJson)
            {
                if (rootIndexEntry == null)
                {
                    if (nonExactIndexEntryName != null)
                    {
                        result.AddError(
                            DiagnosticCodes.MissingIndexJson,
                            $"Archive contains '{nonExactIndexEntryName}' at root, but the entrypoint manifest must be named exactly 'index.json' in lowercase.",
                            nonExactIndexEntryName);
                    }
                    else
                    {
                        result.AddError(
                            DiagnosticCodes.MissingIndexJson,
                            "Automation package archive is missing required root manifest 'index.json'.");
                    }
                }
                else
                {
                    await ValidateIndexJsonEntryAsync(
                        rootIndexEntry,
                        options,
                        result,
                        cancellationToken,
                        path => filePaths.Contains(path),
                        path => archive.GetEntry(path)?.Open());
                }
            }
        }

        return result;
    }

    public async Task<PackageValidationResult> ValidateWorkspaceAsync(
        string workspaceDirectory,
        PackageValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceDirectory);
        options ??= new PackageValidationOptions();

        var result = new PackageValidationResult();

        if (!Directory.Exists(workspaceDirectory))
        {
            result.AddError(
                DiagnosticCodes.ArchiveNotFound,
                $"Workspace directory was not found at '{workspaceDirectory}'.",
                workspaceDirectory);
            return result;
        }

        string indexJsonPath = Path.Combine(workspaceDirectory, "index.json");
        if (options.RequireIndexJson)
        {
            var topFiles = Directory.GetFiles(workspaceDirectory, "*", SearchOption.TopDirectoryOnly);
            var indexFile = topFiles.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "index.json", StringComparison.Ordinal));
            var caseMismatch = topFiles.FirstOrDefault(f => string.Equals(Path.GetFileName(f), "index.json", StringComparison.OrdinalIgnoreCase) && !string.Equals(Path.GetFileName(f), "index.json", StringComparison.Ordinal));

            if (indexFile != null)
            {
                await ValidateIndexJsonFileAsync(
                    indexFile,
                    options,
                    result,
                    cancellationToken,
                    path => File.Exists(Path.Combine(workspaceDirectory, path)),
                    path =>
                    {
                        string fullPath = Path.Combine(workspaceDirectory, path);
                        return File.Exists(fullPath) ? File.OpenRead(fullPath) : null;
                    });
            }
            else if (caseMismatch != null)
            {
                result.AddError(
                    DiagnosticCodes.MissingIndexJson,
                    $"Workspace contains '{Path.GetFileName(caseMismatch)}' at root, but the manifest must be named exactly 'index.json'.",
                    caseMismatch);
            }
            else
            {
                result.AddError(
                    DiagnosticCodes.MissingIndexJson,
                    "Workspace directory is missing required root manifest 'index.json'.",
                    indexJsonPath);
            }
        }

        // Validate workspace file paths
        var allFiles = Directory.GetFiles(workspaceDirectory, "*", SearchOption.AllDirectories);
        var seenCaseInsensitive = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in allFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string relativePath = Path.GetRelativePath(workspaceDirectory, file).Replace('\\', '/');
            if (!PackagePathHelper.ValidateAndNormalizePath(relativePath, out var normalizedPath, out var pathDiags))
            {
                foreach (var diag in pathDiags)
                {
                    result.AddDiagnostic(diag);
                }
                continue;
            }

            if (normalizedPath != null)
            {
                if (seenCaseInsensitive.TryGetValue(normalizedPath, out var existing))
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateEntryPath,
                        $"File '{file}' conflicts with '{existing}' differing only in casing.",
                        file);
                }
                else
                {
                    seenCaseInsensitive[normalizedPath] = file;
                }
            }
        }

        return result;
    }

    public Task<PackageValidationResult> ValidateManifestAsync(
        string indexJsonContent,
        ManifestValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validator = new AutomationManifestValidator();
        var res = validator.Validate(indexJsonContent, options);
        return Task.FromResult(res);
    }

    public Task<PackageValidationResult> ValidateScriptAsync(
        string scriptJsonContent,
        ScriptValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validator = new AutomationScriptValidator();
        var res = validator.Validate(scriptJsonContent, options);
        return Task.FromResult(res);
    }

    public Task<PackageValidationResult> ValidateGraphAsync(
        string graphJsonContent,
        GraphValidationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var validator = new AutomationGraphValidator();
        var res = validator.Validate(graphJsonContent, options);
        return Task.FromResult(res);
    }

    private static async Task ValidateIndexJsonEntryAsync(
        ZipArchiveEntry entry,
        PackageValidationOptions options,
        PackageValidationResult result,
        CancellationToken cancellationToken,
        Func<string, bool>? fileExists = null,
        Func<string, Stream?>? openFileStream = null)
    {
        if (entry.Length == 0)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                "Root manifest 'index.json' is empty (0 bytes).",
                entry.FullName);
            return;
        }

        try
        {
            await using var stream = entry.Open();
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            await ValidateIndexJsonDocumentAsync(doc, options, result, entry.FullName, cancellationToken, fileExists, openFileStream);
        }
        catch (JsonException ex)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Root manifest 'index.json' contains invalid JSON: {ex.Message}",
                entry.FullName);
        }
    }

    private static async Task ValidateIndexJsonFileAsync(
        string filePath,
        PackageValidationOptions options,
        PackageValidationResult result,
        CancellationToken cancellationToken,
        Func<string, bool>? fileExists = null,
        Func<string, Stream?>? openFileStream = null)
    {
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length == 0)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                "Root manifest 'index.json' is empty (0 bytes).",
                filePath);
            return;
        }

        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            await ValidateIndexJsonDocumentAsync(doc, options, result, filePath, cancellationToken, fileExists, openFileStream);
        }
        catch (JsonException ex)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJson,
                $"Root manifest 'index.json' contains invalid JSON: {ex.Message}",
                filePath);
        }
    }

    private static async Task ValidateIndexJsonDocumentAsync(
        JsonDocument doc,
        PackageValidationOptions options,
        PackageValidationResult result,
        string sourcePath,
        CancellationToken cancellationToken,
        Func<string, bool>? fileExists = null,
        Func<string, Stream?>? openFileStream = null)
    {
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            result.AddError(
                DiagnosticCodes.InvalidIndexJsonShape,
                $"Root manifest 'index.json' root must be a JSON object, but found {doc.RootElement.ValueKind}.",
                sourcePath);
            return;
        }

        if (options.ValidateFormatVersion)
        {
            if (!doc.RootElement.TryGetProperty("formatVersion", out var versionProp))
            {
                result.AddError(
                    DiagnosticCodes.MissingFormatVersion,
                    "Root manifest 'index.json' is missing required property 'formatVersion'.",
                    sourcePath);
            }
            else if (versionProp.ValueKind != JsonValueKind.String)
            {
                result.AddError(
                    DiagnosticCodes.InvalidIndexJson,
                    $"Property 'formatVersion' in 'index.json' must be a JSON string, but found {versionProp.ValueKind}.",
                    sourcePath);
            }
            else
            {
                string? versionStr = versionProp.GetString();
                if (string.IsNullOrWhiteSpace(versionStr))
                {
                    result.AddError(
                        DiagnosticCodes.MissingFormatVersion,
                        "Property 'formatVersion' in 'index.json' cannot be empty or whitespace.",
                        sourcePath);
                }
                else
                {
                    var compat = PackageFormatPolicy.CheckCompatibility(
                        versionStr,
                        options.SupportedVersions,
                        options.Migrators,
                        sourcePath);

                    if (!compat.IsCompatible && compat.Diagnostic != null)
                    {
                        result.AddDiagnostic(compat.Diagnostic);
                    }
                }
            }
        }

        if (options.ValidateManifest)
        {
            var manifestOptions = options.ManifestOptions ?? new ManifestValidationOptions
            {
                RequireIdentity = options.RequireFullManifest,
                ValidateFormatVersion = false, // already validated above
                FileExists = options.ValidateReferencedFilesExist ? fileExists : null,
                SourcePath = sourcePath
            };

            var manifestValidator = new AutomationManifestValidator();
            var manifestResult = manifestValidator.Validate(doc, manifestOptions);
            foreach (var diag in manifestResult.Diagnostics)
            {
                result.AddDiagnostic(diag);
            }

            AutomationManifest? parsedManifest = null;
            if ((options.ValidateScriptDocuments || options.ValidateGraphDocuments) && manifestResult.IsValid)
            {
                try
                {
                    parsedManifest = AutomationManifestSerializer.Deserialize(doc.RootElement.GetRawText());
                }
                catch (JsonException)
                {
                    parsedManifest = null;
                }
            }

            if (options.ValidateScriptDocuments && openFileStream != null && manifestResult.IsValid)
            {
                await ValidateReferencedScriptDocumentsAsync(doc, parsedManifest, options, result, openFileStream, cancellationToken);
            }

            if (options.ValidateGraphDocuments && openFileStream != null && manifestResult.IsValid)
            {
                await ValidateReferencedGraphDocumentsAsync(doc, parsedManifest, options, result, openFileStream, cancellationToken);
            }
        }
    }

    private static async Task ValidateReferencedScriptDocumentsAsync(
        JsonDocument manifestDoc,
        AutomationManifest? manifest,
        PackageValidationOptions options,
        PackageValidationResult result,
        Func<string, Stream?> openFileStream,
        CancellationToken cancellationToken)
    {
        var scriptPaths = new List<string>();

        if (manifestDoc.RootElement.TryGetProperty("entrypoint", out var epProp))
        {
            if (epProp.ValueKind == JsonValueKind.Object)
            {
                string kind = epProp.TryGetProperty("kind", out var kp) ? kp.GetString() ?? "" : "";
                string path = epProp.TryGetProperty("path", out var pp) ? pp.GetString() ?? "" : "";
                if (string.Equals(kind, "script", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(path))
                {
                    scriptPaths.Add(path);
                }
            }
            else if (epProp.ValueKind == JsonValueKind.String)
            {
                string path = epProp.GetString() ?? "";
                if (path.StartsWith("automation/scripts/", StringComparison.OrdinalIgnoreCase) ||
                    path.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase) ||
                    path.Contains("/scripts/", StringComparison.OrdinalIgnoreCase))
                {
                    scriptPaths.Add(path);
                }
            }
        }

        if (manifestDoc.RootElement.TryGetProperty("entrypoints", out var epsProp) && epsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in epsProp.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    string kind = item.TryGetProperty("kind", out var kp) ? kp.GetString() ?? "" : "";
                    string path = item.TryGetProperty("path", out var pp) ? pp.GetString() ?? "" : "";
                    if (string.Equals(kind, "script", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(path))
                    {
                        scriptPaths.Add(path);
                    }
                }
            }
        }

        var scriptValidator = new AutomationScriptValidator();
        foreach (var scriptRelPath in scriptPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!PackagePathHelper.ValidateAndNormalizePath(scriptRelPath, out var normalizedPath, out _) || normalizedPath == null)
            {
                continue;
            }

            // Only validate JSON script documents
            if (!normalizedPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Stream? scriptStream = null;
            try
            {
                scriptStream = openFileStream(normalizedPath);
                if (scriptStream != null)
                {
                    using (scriptStream)
                    using (var reader = new StreamReader(scriptStream))
                    {
                        string scriptJson = await reader.ReadToEndAsync(cancellationToken);
                        bool hasManifestVars = manifest != null &&
                            ((manifest.Variables != null && manifest.Variables.Count > 0) ||
                             (manifest.Environment != null && manifest.Environment.Count > 0));
                        var scriptOptions = options.ScriptOptions ?? new ScriptValidationOptions
                        {
                            SourcePath = normalizedPath,
                            Manifest = manifest,
                            RequireDeclaredVariables = hasManifestVars
                        };
                        var scriptValidation = scriptValidator.Validate(scriptJson, scriptOptions);
                        foreach (var diag in scriptValidation.Diagnostics)
                        {
                            result.AddDiagnostic(diag);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidScriptJson,
                    $"Failed to read or parse referenced script '{normalizedPath}': {ex.Message}",
                    normalizedPath);
            }
        }
    }

    private static async Task ValidateReferencedGraphDocumentsAsync(
        JsonDocument manifestDoc,
        AutomationManifest? manifest,
        PackageValidationOptions options,
        PackageValidationResult result,
        Func<string, Stream?> openFileStream,
        CancellationToken cancellationToken)
    {
        var graphPaths = new List<string>();

        if (manifestDoc.RootElement.TryGetProperty("entrypoint", out var epProp))
        {
            if (epProp.ValueKind == JsonValueKind.Object)
            {
                string kind = epProp.TryGetProperty("kind", out var kp) ? kp.GetString() ?? "" : "";
                string path = epProp.TryGetProperty("path", out var pp) ? pp.GetString() ?? "" : "";
                if (string.Equals(kind, "graph", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(path))
                {
                    graphPaths.Add(path);
                }
            }
            else if (epProp.ValueKind == JsonValueKind.String)
            {
                string path = epProp.GetString() ?? "";
                if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith("automation/scripts/", StringComparison.OrdinalIgnoreCase) &&
                    !path.StartsWith("scripts/", StringComparison.OrdinalIgnoreCase) &&
                    !path.Contains("/scripts/", StringComparison.OrdinalIgnoreCase))
                {
                    graphPaths.Add(path);
                }
            }
        }

        if (manifestDoc.RootElement.TryGetProperty("entrypoints", out var epsProp) && epsProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in epsProp.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    string kind = item.TryGetProperty("kind", out var kp) ? kp.GetString() ?? "" : "";
                    string path = item.TryGetProperty("path", out var pp) ? pp.GetString() ?? "" : "";
                    if (string.Equals(kind, "graph", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(path))
                    {
                        graphPaths.Add(path);
                    }
                }
            }
        }

        var graphValidator = new AutomationGraphValidator();
        foreach (var graphRelPath in graphPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!PackagePathHelper.ValidateAndNormalizePath(graphRelPath, out var normalizedPath, out _) || normalizedPath == null)
            {
                continue;
            }

            // Only validate JSON graph documents
            if (!normalizedPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Stream? graphStream = null;
            try
            {
                graphStream = openFileStream(normalizedPath);
                if (graphStream != null)
                {
                    using (graphStream)
                    using (var reader = new StreamReader(graphStream))
                    {
                        string graphJson = await reader.ReadToEndAsync(cancellationToken);
                        bool hasManifestVars = manifest != null &&
                            ((manifest.Variables != null && manifest.Variables.Count > 0) ||
                             (manifest.Environment != null && manifest.Environment.Count > 0));
                        var graphOptions = options.GraphOptions ?? new GraphValidationOptions
                        {
                            SourcePath = normalizedPath,
                            Manifest = manifest,
                            RequireDeclaredVariables = hasManifestVars,
                            RequireDeclaredVariablesInExpressions = false
                        };
                        var graphValidation = graphValidator.Validate(graphJson, graphOptions);
                        foreach (var diag in graphValidation.Diagnostics)
                        {
                            result.AddDiagnostic(diag);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                result.AddError(
                    GraphDiagnosticCodes.InvalidGraphJson,
                    $"Failed to read or parse referenced graph '{normalizedPath}': {ex.Message}",
                    normalizedPath);
            }
        }
    }
}

