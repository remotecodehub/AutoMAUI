using System.IO.Compression;

namespace AutoSerialization;

/// <summary>
/// Configurable options for building an automation package ZIP from a workspace directory.
/// </summary>
public sealed class PackageBuildOptions
{
    /// <summary>
    /// When true, forces deterministic package creation:
    /// entries are sorted ordinally by relative path and timestamps are normalized.
    /// Default is true.
    /// </summary>
    public bool Deterministic { get; init; } = true;

    /// <summary>
    /// Fixed timestamp used for archive entries when Deterministic is true.
    /// Default is 2026-01-01T00:00:00Z.
    /// </summary>
    public DateTimeOffset? DeterministicTimestamp { get; init; } = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Compression level to use when compressing entries.
    /// Default is Optimal.
    /// </summary>
    public CompressionLevel CompressionLevel { get; init; } = CompressionLevel.Optimal;

    /// <summary>
    /// Set of directory names and file names to exclude from the package when scanning a workspace directory.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedPatterns { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        "bin",
        "obj",
        ".idea",
        "node_modules",
        ".DS_Store",
        "Thumbs.db"
    };

    /// <summary>
    /// Whether to validate the workspace (including index.json) prior to building the archive.
    /// Default is true.
    /// </summary>
    public bool ValidateBeforeBuilding { get; init; } = true;
}

