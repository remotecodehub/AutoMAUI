using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// Secret-free HTTP response DTO describing a tracked inference compute provisioning operation and instance.
/// </summary>
public sealed record ProvisionedInstanceResponse(
    Guid Id,
    ComputeProviderKind Provider,
    string? ProviderResourceId,
    string RuntimeRole,
    string ModelRepoId,
    string ModelFilename,
    string? ModelRevision,
    string? RequestedGpuType,
    int RequestedGpuCount,
    int? RequestedVramGb,
    int ContextSize,
    int GpuLayers,
    ProvisioningLifecycleState State,
    string? InferenceEndpoint,
    TunnelMode TunnelMode,
    string? TunnelEndpoint,
    string? NotebookSessionName,
    string? NotebookExecutionStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? LastHealthCheckAtUtc,
    string? LastErrorCode,
    string? LastErrorMessage,
    DateTimeOffset? TerminatedAtUtc,
    bool IsStaleEndpoint,
    bool IsActive,
    bool SupportsLiveInferenceEndpoint = true,
    string? NotebookUrl = null,
    string? ExecutionMode = null,
    string? DetectedAccelerator = null,
    string? OutputArtifactsSummary = null,
    DateTimeOffset? CompletedAtUtc = null,
    Guid? ProviderProfileId = null,
    bool IsConnected = false,
    bool IsArchived = false,
    DateTimeOffset? ArchivedAtUtc = null);
