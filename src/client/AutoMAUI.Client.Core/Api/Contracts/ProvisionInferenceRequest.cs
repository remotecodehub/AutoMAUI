namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/v1/provision</c>.
/// </summary>
public sealed class ProvisionInferenceRequest
{
    /// <summary>Gets or sets the target compute provider.</summary>
    public ComputeProviderKind Provider { get; set; } = ComputeProviderKind.RunPod;

    /// <summary>Gets or sets the optional Hugging Face model repository identifier.</summary>
    public string? ModelRepoId { get; set; }

    /// <summary>Gets or sets the optional GGUF model filename.</summary>
    public string? ModelFilename { get; set; }

    /// <summary>Gets or sets the optional Hugging Face model revision.</summary>
    public string? ModelRevision { get; set; }

    /// <summary>Gets or sets the optional GPU model name.</summary>
    public string? GpuType { get; set; }

    /// <summary>Gets or sets the requested GPU count.</summary>
    public int GpuCount { get; set; } = 1;

    /// <summary>Gets or sets the optional minimum VRAM requirement in GB.</summary>
    public int? MinVramGb { get; set; }

    /// <summary>Gets or sets the optional maximum hourly USD price cap.</summary>
    public decimal? MaxHourlyPriceUsd { get; set; }

    /// <summary>Gets or sets the optional context size.</summary>
    public int? ContextSize { get; set; }

    /// <summary>Gets or sets the optional GPU layer offload count.</summary>
    public int? GpuLayers { get; set; }

    /// <summary>Gets or sets the desired network exposure / tunnel mode.</summary>
    public TunnelMode TunnelMode { get; set; } = TunnelMode.CloudflareQuickTunnel;

    /// <summary>Gets or sets an optional portable Docker image reference override.</summary>
    public string? DockerImage { get; set; }

    /// <summary>Gets or sets an optional Colab session name override.</summary>
    public string? ColabSessionName { get; set; }

    /// <summary>Gets or sets whether duplicate active provisioning is permitted.</summary>
    public bool AllowDuplicateActive { get; set; }

    /// <summary>Gets or sets an optional explicit Kaggle execution mode.</summary>
    public string? KaggleExecutionMode { get; set; }

    /// <summary>Gets or sets an optional Kaggle kernel slug override.</summary>
    public string? KaggleKernelSlug { get; set; }

    /// <summary>Gets or sets an optional explicit multi-account provider profile identifier.</summary>
    public Guid? ProviderProfileId { get; set; }
}
