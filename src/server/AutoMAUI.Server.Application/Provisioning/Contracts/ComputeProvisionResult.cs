using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Outcome reported by an <see cref="Ports.IComputeProvider"/> after attempting to provision an inference resource.
/// </summary>
/// <param name="IsSuccess">Whether provider-side allocation succeeded.</param>
/// <param name="ResultingState">The resulting lifecycle state reported by the provider.</param>
/// <param name="ProviderResourceId">The provider-assigned pod, instance, or notebook session ID.</param>
/// <param name="InferenceEndpoint">The discovered OpenAI-compatible inference base URL, if already available.</param>
/// <param name="TunnelEndpoint">The Cloudflare Quick Tunnel URL or Named Tunnel hostname, if applicable.</param>
/// <param name="NotebookExecutionStatus">Colab-specific notebook execution status summary, if applicable.</param>
/// <param name="ErrorCode">Machine-readable error code when unsuccessful (e.g. <c>PROVIDER_AUTH_INVALID</c>, <c>PROVIDER_QUOTA_EXHAUSTED</c>).</param>
/// <param name="SafeErrorMessage">Secret-redacted diagnostic error message when unsuccessful.</param>
public sealed record ComputeProvisionResult(
    bool IsSuccess,
    ProvisioningLifecycleState ResultingState,
    string? ProviderResourceId = null,
    string? InferenceEndpoint = null,
    string? TunnelEndpoint = null,
    string? NotebookExecutionStatus = null,
    string? ErrorCode = null,
    string? SafeErrorMessage = null);
