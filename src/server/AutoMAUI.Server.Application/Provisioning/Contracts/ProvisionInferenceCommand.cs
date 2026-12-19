using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Application command requesting provisioning of an external or notebook-based inference instance.
/// </summary>
/// <param name="Provider">The target compute provider.</param>
/// <param name="ModelRepoId">Optional Hugging Face repository ID (falls back to configured default).</param>
/// <param name="ModelFilename">Optional GGUF filename (falls back to configured default).</param>
/// <param name="ModelRevision">Optional Hugging Face revision/branch.</param>
/// <param name="GpuType">Optional GPU model identifier.</param>
/// <param name="GpuCount">Requested GPU count (default 1).</param>
/// <param name="MinVramGb">Optional minimum VRAM requirement in GB.</param>
/// <param name="MaxHourlyPriceUsd">Optional hourly price ceiling in USD (used by marketplace providers such as Vast.ai).</param>
/// <param name="ContextSize">Optional llama.cpp context size.</param>
/// <param name="GpuLayers">Optional GPU offload layer count (<c>-1</c> for full offload).</param>
/// <param name="TunnelMode">Desired network exposure / Cloudflare Tunnel mode.</param>
/// <param name="DockerImage">Optional portable Docker image override for container-based providers.</param>
/// <param name="ColabSessionName">Optional Colab session name override.</param>
/// <param name="AllowDuplicateActive">When <see langword="false"/> (default), prevents duplicate active provisioning for the same provider and model.</param>
/// <param name="KaggleExecutionMode">Optional explicit Kaggle execution mode (<see cref="KaggleExecutionMode.Interactive"/> or <see cref="KaggleExecutionMode.Programmatic"/>).</param>
/// <param name="KaggleKernelSlug">Optional Kaggle kernel slug override (<c>slug</c> or <c>owner/slug</c>).</param>
/// <param name="ProviderProfileId">Optional explicit multi-account provider profile identifier to bind to this operation.</param>
public sealed record ProvisionInferenceCommand(
    ComputeProviderKind Provider,
    string? ModelRepoId = null,
    string? ModelFilename = null,
    string? ModelRevision = null,
    string? GpuType = null,
    int GpuCount = 1,
    int? MinVramGb = null,
    decimal? MaxHourlyPriceUsd = null,
    int? ContextSize = null,
    int? GpuLayers = null,
    TunnelMode TunnelMode = TunnelMode.CloudflareQuickTunnel,
    string? DockerImage = null,
    string? ColabSessionName = null,
    bool AllowDuplicateActive = false,
    KaggleExecutionMode? KaggleExecutionMode = null,
    string? KaggleKernelSlug = null,
    Guid? ProviderProfileId = null);
