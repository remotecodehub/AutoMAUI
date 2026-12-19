namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Secret-free GGUF model configuration, availability, and download progress snapshot.</summary>
public sealed record ModelStatusSnapshot(
    ModelDownloadState State,
    string? RepositoryId,
    string? Filename,
    string Revision,
    string ModelsDirectory,
    string? ResolvedFilePath,
    bool IsConfigured,
    bool IsAvailable,
    long? FileSizeBytes,
    long BytesDownloaded,
    long? TotalBytes,
    double? ProgressPercent,
    bool HasHuggingFaceToken,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string SafeMessage);
