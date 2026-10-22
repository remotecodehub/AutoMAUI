namespace AutoSerialization;

/// <summary>
/// Summary metadata and inspection details extracted from an automation package.
/// </summary>
public sealed class AutomationPackageMetadata
{
    public required string? FormatVersion { get; init; }
    public required string? IndexJsonRaw { get; init; }
    public AutomationManifest? Manifest { get; init; }
    public required IReadOnlyList<PackageEntryInfo> Entries { get; init; }
    public required long TotalCompressedBytes { get; init; }
    public required long TotalUncompressedBytes { get; init; }

    public int EntryCount => Entries.Count;
}

