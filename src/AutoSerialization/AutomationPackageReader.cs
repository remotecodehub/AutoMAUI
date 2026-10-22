using System.IO.Compression;
using System.Text.Json;

namespace AutoSerialization;

/// <summary>
/// Inspects an automation package ZIP archive and produces structured metadata without executing scripts or modifying state.
/// </summary>
public sealed class AutomationPackageReader : IAutomationPackageReader
{
    public async Task<AutomationPackageMetadata> InspectAsync(
        string archivePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);

        if (!File.Exists(archivePath))
        {
            throw new FileNotFoundException($"Package archive was not found at '{archivePath}'.", archivePath);
        }

        await using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        return await InspectAsync(stream, cancellationToken);
    }

    public async Task<AutomationPackageMetadata> InspectAsync(
        Stream archiveStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);

        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);

        var entries = new List<PackageEntryInfo>(archive.Entries.Count);
        long totalCompressed = 0;
        long totalUncompressed = 0;
        string? formatVersion = null;
        string? indexJsonRaw = null;
        AutomationManifest? manifest = null;

        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            bool isDirectory = PackagePathHelper.IsDirectoryEntry(entry.FullName);
            string normalizedPath = entry.FullName.Replace('\\', '/');

            entries.Add(new PackageEntryInfo(
                Path: normalizedPath,
                CompressedBytes: entry.CompressedLength,
                UncompressedBytes: entry.Length,
                LastWriteTime: entry.LastWriteTime,
                IsDirectory: isDirectory));

            totalCompressed += entry.CompressedLength;
            totalUncompressed += entry.Length;

            if (string.Equals(normalizedPath, "index.json", StringComparison.Ordinal) && !isDirectory)
            {
                using var reader = new StreamReader(entry.Open());
                indexJsonRaw = await reader.ReadToEndAsync(cancellationToken);

                try
                {
                    using var doc = JsonDocument.Parse(indexJsonRaw);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                        doc.RootElement.TryGetProperty("formatVersion", out var versionProp) &&
                        versionProp.ValueKind == JsonValueKind.String)
                    {
                        formatVersion = versionProp.GetString();
                    }

                    manifest = AutomationManifestSerializer.Deserialize(indexJsonRaw);
                }
                catch (JsonException)
                {
                    // Malformed JSON is recorded as raw text; formatVersion remains null
                }
            }
        }

        return new AutomationPackageMetadata
        {
            FormatVersion = formatVersion,
            IndexJsonRaw = indexJsonRaw,
            Manifest = manifest,
            Entries = entries,
            TotalCompressedBytes = totalCompressed,
            TotalUncompressedBytes = totalUncompressed
        };
    }
}

