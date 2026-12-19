using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Normalized provider-agnostic provisioning request passed from Application to an <see cref="Ports.IComputeProvider"/>.
/// </summary>
/// <param name="OperationId">The persisted operation identifier.</param>
/// <param name="Provider">The target compute provider.</param>
/// <param name="ModelRepoId">The Hugging Face repository ID.</param>
/// <param name="ModelFilename">The GGUF filename.</param>
/// <param name="ModelRevision">Optional Hugging Face revision.</param>
/// <param name="GpuType">Optional GPU model identifier.</param>
/// <param name="GpuCount">Requested GPU count.</param>
/// <param name="MinVramGb">Optional minimum VRAM in GB.</param>
/// <param name="MaxHourlyPriceUsd">Optional max hourly price in USD.</param>
/// <param name="ContextSize">Configured context size.</param>
/// <param name="GpuLayers">Configured GPU layer count.</param>
/// <param name="TunnelMode">Requested tunnel mode.</param>
/// <param name="DockerImage">Portable inference Docker image to run on container providers.</param>
/// <param name="ColabSessionName">Optional Colab session name.</param>
/// <param name="KaggleExecutionMode">Optional explicit Kaggle execution mode.</param>
/// <param name="KaggleKernelSlug">Optional Kaggle kernel slug override.</param>
/// <param name="ProviderProfileId">Optional bound multi-account provider profile identifier.</param>
/// <param name="ResolvedProfileSecret">Optional ephemeral runtime secret resolved from the bound profile's secret reference. Never logged or persisted.</param>
/// <param name="ProfileMetadataJson">Optional non-secret provider metadata JSON from the bound profile.</param>
public sealed record ComputeProvisionRequest(
    Guid OperationId,
    ComputeProviderKind Provider,
    string ModelRepoId,
    string ModelFilename,
    string? ModelRevision,
    string? GpuType,
    int GpuCount,
    int? MinVramGb,
    decimal? MaxHourlyPriceUsd,
    int ContextSize,
    int GpuLayers,
    TunnelMode TunnelMode,
    string DockerImage,
    string? ColabSessionName,
    KaggleExecutionMode? KaggleExecutionMode = null,
    string? KaggleKernelSlug = null,
    Guid? ProviderProfileId = null,
    string? ResolvedProfileSecret = null,
    string? ProfileMetadataJson = null);
