namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Represents a request to update the active GGUF model source or local storage configuration.
/// </summary>
/// <param name="RepositoryId">The Hugging Face repository identifier (for example, <c>owner/repo</c>).</param>
/// <param name="Filename">The GGUF filename within the repository.</param>
/// <param name="Revision">The optional Hugging Face revision or branch (defaults to <c>main</c>).</param>
/// <param name="LocalPath">An optional explicit local file path override.</param>
/// <param name="HuggingFaceToken">An optional Hugging Face token stored only in memory; never returned or persisted.</param>
public sealed record ModelConfigurationRequest(
    string? RepositoryId,
    string? Filename,
    string? Revision = null,
    string? LocalPath = null,
    string? HuggingFaceToken = null);
