using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Persists strictly non-sensitive desktop initial setup progress so users can resume setup across restarts.
/// Never stores API keys, Hugging Face tokens, Cloudflare tunnel tokens, or administrative keys.
/// </summary>
public sealed class SetupWizardProgress
{
    /// <summary>Gets or sets the active zero-based wizard step index.</summary>
    public int CurrentStepIndex { get; set; }

    /// <summary>Gets or sets the highest completed step index (-1 when none completed).</summary>
    public int HighestCompletedStepIndex { get; set; } = -1;

    /// <summary>Gets or sets a value indicating whether initial setup has been completed.</summary>
    public bool IsCompleted { get; set; }

    /// <summary>Gets or sets the user-selected Server API base address override (non-secret).</summary>
    public string? ServerBaseAddress { get; set; }

    /// <summary>Gets or sets the selected GPU compute provider (GoogleColab, RunPod, VastAi, or LambdaCloud).</summary>
    public ComputeProviderKind SelectedProvider { get; set; } = ComputeProviderKind.GoogleColab;

    /// <summary>Gets or sets the explicitly selected multi-account provider profile identifier.</summary>
    public Guid? SelectedProviderProfileId { get; set; }

    /// <summary>Gets or sets an optional Google Colab session name override.</summary>
    public string? ColabSessionName { get; set; }

    /// <summary>Gets or sets the configured Hugging Face repository ID.</summary>
    public string ModelRepoId { get; set; } = "Qwen/Qwen2.5-1.5B-Instruct-GGUF";

    /// <summary>Gets or sets the configured GGUF filename.</summary>
    public string ModelFilename { get; set; } = "qwen2.5-1.5b-instruct-q4_k_m.gguf";

    /// <summary>Gets or sets the optional Hugging Face model revision.</summary>
    public string? ModelRevision { get; set; }

    /// <summary>Gets or sets the configured portable Docker image reference.</summary>
    public string DockerImage { get; set; } = DockerImageReference.CreateCanonicalDefault().FullReference;

    /// <summary>Gets or sets the configured network exposure / tunnel mode.</summary>
    public TunnelMode TunnelMode { get; set; } = TunnelMode.CloudflareQuickTunnel;

    /// <summary>Gets or sets the optional non-secret Cloudflare Named Tunnel hostname.</summary>
    public string? CloudflareTunnelHostname { get; set; }

    /// <summary>Gets or sets the requested GPU type.</summary>
    public string GpuType { get; set; } = "NVIDIA RTX A4000";

    /// <summary>Gets or sets the requested GPU count.</summary>
    public int GpuCount { get; set; } = 1;

    /// <summary>Gets or sets the optional minimum VRAM requirement in GB.</summary>
    public int? MinVramGb { get; set; } = 16;

    /// <summary>Gets or sets the optional maximum hourly USD price cap (Vast.ai).</summary>
    public decimal? MaxHourlyPriceUsd { get; set; } = 0.50m;

    /// <summary>Gets or sets the configured context size.</summary>
    public int ContextSize { get; set; } = 4096;

    /// <summary>Gets or sets the configured GPU layer offload count.</summary>
    public int GpuLayers { get; set; } = -1;

    /// <summary>Gets or sets the last provisioned instance identifier, if any.</summary>
    public Guid? LastProvisionedInstanceId { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the last update.</summary>
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
