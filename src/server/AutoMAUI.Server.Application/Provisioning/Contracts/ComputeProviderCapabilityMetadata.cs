using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Describes the operational capabilities, billing tier, and limitations of a registered compute provider
/// so clients and operators can select providers transparently.
/// </summary>
/// <param name="Provider">The compute provider kind.</param>
/// <param name="DisplayName">Human-readable provider name.</param>
/// <param name="BillingTier">Billing tier classification (e.g. <c>FreeQuotaLimited</c>, <c>PayAsYouGo</c>).</param>
/// <param name="ExecutionModel">Execution model (<c>BatchNotebook</c>, <c>InteractiveNotebook</c>, <c>DockerContainer</c>, <c>VirtualMachine</c>).</param>
/// <param name="SupportsLiveInferenceEndpoint">Whether the provider supports exposing a live OpenAI-compatible HTTP inference endpoint.</param>
/// <param name="SupportsCloudflareTunnel">Whether Cloudflare Tunnel exposure is permitted and supported.</param>
/// <param name="SupportsProgrammaticTermination">Whether the provider API/CLI supports stopping a running workload programmatically.</param>
/// <param name="IsEphemeralRuntime">Whether runtime memory and filesystem are ephemeral.</param>
/// <param name="RequiresAccountAuthentication">Whether user account authentication or API credentials are required.</param>
/// <param name="Limitations">Explicit operational and quota limitations for this provider.</param>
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
    IReadOnlyList<string> Limitations);
