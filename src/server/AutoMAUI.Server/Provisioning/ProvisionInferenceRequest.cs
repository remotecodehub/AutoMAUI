using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// HTTP request payload for provisioning an external GPU or Google Colab notebook inference instance.
/// Never accepts or returns secrets in request/response logs.
/// </summary>
public sealed class ProvisionInferenceRequest
{
    /// <summary>
    /// Gets or sets the target compute provider (<c>GoogleColab</c>, <c>RunPod</c>, <c>VastAi</c>, or <c>LambdaCloud</c>).
    /// </summary>
    public ComputeProviderKind Provider { get; set; }

    /// <summary>
    /// Gets or sets the optional Hugging Face model repository identifier.
    /// </summary>
    public string? ModelRepoId { get; set; }

    /// <summary>
    /// Gets or sets the optional GGUF model filename.
    /// </summary>
    public string? ModelFilename { get; set; }

    /// <summary>
    /// Gets or sets the optional Hugging Face model revision.
    /// </summary>
    public string? ModelRevision { get; set; }

    /// <summary>
    /// Gets or sets the optional GPU model name (e.g. <c>T4</c>, <c>RTX 4090</c>, <c>gpu_1x_a10</c>).
    /// </summary>
    public string? GpuType { get; set; }

    /// <summary>
    /// Gets or sets the requested GPU count (default 1).
    /// </summary>
    public int GpuCount { get; set; } = 1;

    /// <summary>
    /// Gets or sets the optional minimum VRAM requirement in GB.
    /// </summary>
    public int? MinVramGb { get; set; }

    /// <summary>
    /// Gets or sets the optional maximum hourly USD price cap (for marketplace providers such as Vast.ai).
    /// </summary>
    public decimal? MaxHourlyPriceUsd { get; set; }

    /// <summary>
    /// Gets or sets the optional llama.cpp context size.
    /// </summary>
    public int? ContextSize { get; set; }

    /// <summary>
    /// Gets or sets the optional GPU layer offload count (<c>-1</c> for full offload).
    /// </summary>
    public int? GpuLayers { get; set; }

    /// <summary>
    /// Gets or sets the desired network exposure / Cloudflare Tunnel mode.
    /// </summary>
    public TunnelMode TunnelMode { get; set; } = TunnelMode.CloudflareQuickTunnel;

    /// <summary>
    /// Gets or sets an optional portable Docker image tag override for container-based providers.
    /// </summary>
    public string? DockerImage { get; set; }

    /// <summary>
    /// Gets or sets an optional Colab session name override.
    /// </summary>
    public string? ColabSessionName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether duplicate active provisioning for the same provider and model is permitted.
    /// </summary>
    public bool AllowDuplicateActive { get; set; }

    /// <summary>
    /// Gets or sets an optional explicit Kaggle execution mode (<c>Interactive</c> or <c>Programmatic</c>).
    /// </summary>
    public KaggleExecutionMode? KaggleExecutionMode { get; set; }

    /// <summary>
    /// Gets or sets an optional Kaggle kernel slug override (<c>slug</c> or <c>owner/slug</c>).
    /// </summary>
    public string? KaggleKernelSlug { get; set; }

    /// <summary>
    /// Gets or sets an optional explicit multi-account provider profile identifier to bind to this operation.
    /// </summary>
    public Guid? ProviderProfileId { get; set; }
}
