using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Configures local GGUF model storage, Hugging Face source defaults, and bounded download settings.
/// </summary>
public sealed class ModelStorageOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="ModelStorageOptions"/>.
    /// </summary>
    public const string SectionName = "ModelStorage";

    /// <summary>
    /// Gets or sets the directory where local GGUF model files are stored and discovered.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string ModelsDirectory { get; set; } = "/models";

    /// <summary>
    /// Gets or sets an optional explicit local file path override for the active GGUF model.
    /// </summary>
    public string? ModelPath { get; set; }

    /// <summary>
    /// Gets or sets the optional configured Hugging Face repository identifier (for example, <c>Qwen/Qwen2.5-1.5B-Instruct-GGUF</c>).
    /// </summary>
    public string? RepositoryId { get; set; }

    /// <summary>
    /// Gets or sets the optional configured GGUF filename within the repository.
    /// </summary>
    public string? Filename { get; set; }

    /// <summary>
    /// Gets or sets the Hugging Face repository revision or branch name.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Revision { get; set; } = "main";

    /// <summary>
    /// Gets or sets the base URL used to download Hugging Face artifacts.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string HuggingFaceBaseUrl { get; set; } = "https://huggingface.co";

    /// <summary>
    /// Gets or sets the minimum file size in bytes required to treat a GGUF model file as valid and complete.
    /// </summary>
    [Range(1, long.MaxValue)]
    public long MinimumValidFileSizeBytes { get; set; } = 1_048_576;

    /// <summary>
    /// Gets or sets the maximum duration, in seconds, permitted for a single model download operation.
    /// </summary>
    [Range(10, 7200)]
    public int DownloadTimeoutSeconds { get; set; } = 1800;
}
