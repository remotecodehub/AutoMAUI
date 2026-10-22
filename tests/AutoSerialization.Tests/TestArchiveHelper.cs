using System.IO.Compression;
using System.Text;

namespace AutoSerialization.Tests;

/// <summary>
/// Helper utilities for constructing in-memory ZIP archives and workspace directories for testing.
/// </summary>
internal static class TestArchiveHelper
{
    public static MemoryStream CreateValidArchiveStream(
        string formatVersion = "0.1",
        IDictionary<string, string>? additionalEntries = null)
    {
        var entries = new Dictionary<string, string>
        {
            ["index.json"] = $$"""{ "formatVersion": "{{formatVersion}}" }"""
        };

        if (additionalEntries != null)
        {
            foreach (var (key, value) in additionalEntries)
            {
                entries[key] = value;
            }
        }

        return CreateArchiveStream(entries);
    }

    public static MemoryStream CreateArchiveStream(IDictionary<string, string> entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path, CompressionLevel.Optimal);
                using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    public static MemoryStream CreateRawArchiveStream(Action<ZipArchive> configure)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            configure(archive);
        }

        stream.Position = 0;
        return stream;
    }
}

