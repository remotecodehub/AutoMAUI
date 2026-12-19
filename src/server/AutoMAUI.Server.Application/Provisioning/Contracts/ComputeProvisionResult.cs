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
/// <param name="NotebookUrl">Viewer URL for notebook-based providers (distinct from <paramref name="InferenceEndpoint"/>).</param>
/// <param name="ExecutionMode">Explicit execution mode used for notebook-based providers.</param>
/// <param name="DetectedAccelerator">Actual GPU/accelerator detected during notebook execution, if available.</param>
/// <param name="OutputArtifactsSummary">Safe non-secret summary of notebook output artifacts and batch smoke-test results.</param>
public sealed record ComputeProvisionResult(
    bool IsSuccess,
    ProvisioningLifecycleState ResultingState,
    string? ProviderResourceId = null,
    string? InferenceEndpoint = null,
    string? TunnelEndpoint = null,
    string? NotebookExecutionStatus = null,
    string? ErrorCode = null,
    string? SafeErrorMessage = null,
    string? NotebookUrl = null,
    string? ExecutionMode = null,
    string? DetectedAccelerator = null,
    string? OutputArtifactsSummary = null);
