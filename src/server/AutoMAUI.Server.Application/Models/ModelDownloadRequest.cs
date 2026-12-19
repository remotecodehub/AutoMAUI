namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Represents a request to download or verify the configured GGUF model on local storage.
/// </summary>
/// <param name="RepositoryId">An optional Hugging Face repository identifier override.</param>
/// <param name="Filename">An optional GGUF filename override.</param>
/// <param name="Revision">An optional Hugging Face revision override.</param>
/// <param name="ForceRedownload">When <see langword="true"/>, re-downloads the file even if a valid cached copy exists.</param>
/// <param name="Wait">When <see langword="true"/>, awaits download completion before returning; otherwise starts asynchronously.</param>
public sealed record ModelDownloadRequest(
    string? RepositoryId = null,
    string? Filename = null,
    string? Revision = null,
    bool ForceRedownload = false,
    bool Wait = false);
