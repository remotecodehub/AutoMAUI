namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Describes operational capabilities, billing tier, and limitations returned by <c>GET /api/v1/provision/providers</c>.</summary>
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
    IReadOnlyList<string>? SupportedTunnelModes = null);
