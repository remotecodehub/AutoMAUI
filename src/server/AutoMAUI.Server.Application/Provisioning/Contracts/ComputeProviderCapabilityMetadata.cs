using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Describes the operational capabilities, billing tier, authentication mode, supported GPU types,
/// tunnel modes, and lifecycle actions of a registered compute provider so clients can render typed controls accurately.
/// </summary>
public sealed record ComputeProviderCapabilityMetadata(
    ComputeProviderKind Provider,
    string DisplayName,
    string BillingTier,
    string ExecutionModel,
    bool SupportsLiveInferenceEndpoint,
    bool SupportsCloudflareTunnel,
    bool SupportsProgrammaticTermination,
    bool IsEphemeralRuntime,
    bool RequiresAccountAuthentication,
    IReadOnlyList<string> Limitations,
    bool SupportsConnect = true,
    bool SupportsDisconnect = true,
    bool SupportsStopSuspend = false,
    bool SupportsResume = false,
    bool SupportsArchive = true,
    string AuthMode = "ApiKey",
    IReadOnlyList<string>? SupportedGpuTypes = null,
    IReadOnlyList<TunnelMode>? SupportedTunnelModes = null);
