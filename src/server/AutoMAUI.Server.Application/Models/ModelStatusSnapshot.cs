namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Represents the secret-free configuration, availability, and download progress snapshot of the active GGUF model.
/// </summary>
/// <param name="State">The current lifecycle state of the model.</param>
/// <param name="RepositoryId">The configured Hugging Face repository identifier, when set.</param>
/// <param name="Filename">The configured GGUF filename, when set.</param>
/// <param name="Revision">The configured Hugging Face revision or branch.</param>
/// <param name="ModelsDirectory">The configured local models storage directory.</param>
/// <param name="ResolvedFilePath">The resolved target local file path, when determinable.</param>
/// <param name="IsConfigured">Whether a model source or explicit local model path is configured.</param>
/// <param name="IsAvailable">Whether a validated local model file currently exists.</param>
/// <param name="FileSizeBytes">The size in bytes of the validated local model file, when available.</param>
/// <param name="BytesDownloaded">The number of bytes downloaded during the current or latest transfer.</param>
/// <param name="TotalBytes">The expected total byte length reported by the remote server, when known.</param>
/// <param name="ProgressPercent">The computed download progress percentage in the range 0 to 100, when known.</param>
/// <param name="HasHuggingFaceToken">Whether a Hugging Face authentication token is currently configured in memory or environment.</param>
/// <param name="StartedAtUtc">The UTC timestamp when the latest download started, if applicable.</param>
/// <param name="CompletedAtUtc">The UTC timestamp when the latest download finished, if applicable.</param>
/// <param name="UpdatedAtUtc">The UTC timestamp of this status snapshot.</param>
/// <param name="SafeMessage">A safe, secret-free status or diagnostic message suitable for clients and logs.</param>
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
