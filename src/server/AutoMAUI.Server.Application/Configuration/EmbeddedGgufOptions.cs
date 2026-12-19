using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents configuration settings for the embedded in-process LLamaSharp GGUF inference provider.
/// </summary>
public sealed class EmbeddedGgufOptions
{
    /// <summary>
    /// Baseline CPU execution backend.
    /// </summary>
    public const string CpuBackend = "Cpu";

    /// <summary>
    /// NVIDIA CUDA 12 GPU acceleration backend.
    /// </summary>
    public const string Cuda12Backend = "Cuda12";

    /// <summary>
    /// Vulkan GPU acceleration backend (for example, AMD Radeon GPUs).
    /// </summary>
    public const string VulkanBackend = "Vulkan";

    /// <summary>
    /// Gets or sets the filesystem path to a local GGUF model file.
    /// Must be provided via configuration or environment variables; never hardcode machine-specific paths in source control.
    /// </summary>
    public string? ModelPath { get; set; }

    /// <summary>
    /// Gets or sets the explicitly selected native execution backend (<c>Cpu</c>, <c>Cuda12</c>, or <c>Vulkan</c>).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string Backend { get; set; } = CpuBackend;

    /// <summary>
    /// Gets or sets a value indicating whether falling back to CPU is permitted when an explicitly requested GPU backend is unavailable.
    /// Defaults to <see langword="false"/> so GPU acceleration requests never silently succeed on CPU.
    /// </summary>
    public bool AllowCpuFallback { get; set; }

    /// <summary>
    /// Gets or sets the context window size in tokens.
    /// </summary>
    [Range(256, 131_072)]
    public uint ContextSize { get; set; } = 4096;

    /// <summary>
    /// Gets or sets the number of model layers to offload to a GPU. Defaults to <c>0</c> for CPU-only execution.
    /// </summary>
    [Range(0, 512)]
    public int GpuLayerCount { get; set; }

    /// <summary>
    /// Gets or sets the optional CPU thread count used during token generation.
    /// </summary>
    [Range(1, 256)]
    public int? Threads { get; set; }

    /// <summary>
    /// Gets or sets the optional main GPU device index when multiple GPUs are enumerated by the selected backend.
    /// </summary>
    [Range(0, 16)]
    public int? MainGpu { get; set; }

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
