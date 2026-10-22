namespace AutoSerialization;

/// <summary>
/// Information about a single entry inside an automation package archive.
/// </summary>
public sealed record PackageEntryInfo(
    string Path,
    long CompressedBytes,
    long UncompressedBytes,
    DateTimeOffset LastWriteTime,
    bool IsDirectory);

