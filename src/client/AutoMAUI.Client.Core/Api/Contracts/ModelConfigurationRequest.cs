namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for updating server GGUF model configuration via <c>PUT /api/v1/models/config</c>.</summary>
public sealed record ModelConfigurationRequest(
    string? RepositoryId,
    string? Filename,
    string? Revision = null,
    string? LocalPath = null,
    string? HuggingFaceToken = null);
