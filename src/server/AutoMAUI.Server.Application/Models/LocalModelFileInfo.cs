namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Describes a discovered GGUF model file stored in the configured local models directory.
/// </summary>
/// <param name="Filename">The file name of the local model.</param>
/// <param name="FilePath">The resolved local file path.</param>
/// <param name="SizeBytes">The file size in bytes.</param>
/// <param name="LastModifiedUtc">The UTC timestamp when the file was last modified.</param>
/// <param name="IsValid">Whether the file satisfies the configured minimum valid size threshold.</param>
public sealed record LocalModelFileInfo(
    string Filename,
    string FilePath,
    long SizeBytes,
    DateTimeOffset LastModifiedUtc,
    bool IsValid);
