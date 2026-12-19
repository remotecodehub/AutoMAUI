namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for starting a GGUF model download via <c>POST /api/v1/models/download</c>.</summary>
public sealed record ModelDownloadRequest(
    string? RepositoryId = null,
    string? Filename = null,
    string? Revision = null,
    bool ForceRedownload = false,
    bool Wait = false);
