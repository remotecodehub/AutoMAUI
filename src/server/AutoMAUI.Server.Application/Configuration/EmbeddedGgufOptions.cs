using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents configuration settings for the embedded in-process LLamaSharp GGUF inference provider.
/// </summary>
public sealed class EmbeddedGgufOptions
{
    /// <summary>
    /// Gets or sets the filesystem path to a local GGUF model file.
    /// Must be provided via configuration or environment variables; never hardcode machine-specific paths in source control.
    /// </summary>
    public string? ModelPath { get; set; }

    /// <summary>
    /// Gets or sets the context window size in tokens.
    /// </summary>
    [Range(256, 131_072)]
    public uint ContextSize { get; set; } = 2048;

    /// <summary>
    /// Gets or sets the number of model layers to offload to a GPU. Defaults to <c>0</c> for CPU-only execution.
    /// </summary>
    [Range(0, 512)]
    public int GpuLayerCount { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of tokens generated per structured inference request.
    /// </summary>
    [Range(1, 8192)]
    public int MaxTokens { get; set; } = 512;

    /// <summary>
    /// Gets or sets the sampling temperature. Defaults to <c>0.0</c> for deterministic structured output.
    /// </summary>
    [Range(0.0, 2.0)]
    public float Temperature { get; set; }

    /// <summary>
    /// Gets or sets the nucleus sampling Top-P threshold.
    /// </summary>
    [Range(0.01, 1.0)]
    public float TopP { get; set; } = 0.95f;

    /// <summary>
    /// Gets or sets an optional deterministic RNG seed for sampling.
    /// </summary>
    public uint? Seed { get; set; } = 42;

    /// <summary>
    /// Gets or sets a value indicating whether GBNF JSON-object grammar constraints should be applied during generation.
    /// </summary>
    public bool UseJsonGrammar { get; set; } = true;
}
