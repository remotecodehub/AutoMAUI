using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// HTTP response DTO returning the currently active and ready inference endpoint metadata.
/// </summary>
public sealed record CurrentInferenceEndpointResponse(
    Guid InstanceId,
    ComputeProviderKind Provider,
    string? ProviderResourceId,
    string ModelFilename,
    string InferenceEndpoint,
    TunnelMode TunnelMode,
    DateTimeOffset? LastHealthCheckAtUtc);
