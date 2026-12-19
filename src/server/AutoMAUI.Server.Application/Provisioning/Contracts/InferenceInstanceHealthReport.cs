using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Comprehensive health check report for a single configured or active inference instance.
/// Never contains API keys, Hugging Face tokens, or tunnel tokens.
/// </summary>
/// <param name="InstanceId">The provisioning operation / instance identifier.</param>
/// <param name="Provider">The compute provider hosting the instance.</param>
/// <param name="ProviderResourceId">The provider resource or Colab session identifier.</param>
/// <param name="GpuType">The requested or assigned GPU type, if applicable.</param>
/// <param name="ModelRepoId">The Hugging Face model repository identifier.</param>
/// <param name="ModelFilename">The GGUF model filename.</param>
/// <param name="NotebookExecutionStatus">Colab notebook execution/session status, if applicable.</param>
/// <param name="ModelAvailable">Whether the expected model was confirmed available via <c>/v1/models</c>.</param>
/// <param name="RuntimeStatus">Current runtime status string (e.g. Ready, Starting, Unreachable).</param>
/// <param name="EndpointAvailable">Whether the inference HTTP endpoint responded.</param>
/// <param name="TunnelStatus">Tunnel connectivity status (e.g. Connected, Direct, Disconnected, Unknown).</param>
/// <param name="AuthenticationStatus">Bearer authentication validation status (e.g. Valid, Unauthorized, NotRequired).</param>
/// <param name="ModelsEndpointSucceeded">Whether <c>GET /v1/models</c> succeeded.</param>
/// <param name="IdentifiedModelId">The model identifier reported by <c>/v1/models</c>, if any.</param>
/// <param name="SmokeTestSucceeded">Whether a bounded <c>/v1/chat/completions</c> generation smoke test produced output.</param>
/// <param name="LatencyMilliseconds">Measured end-to-end check latency in milliseconds, if available.</param>
/// <param name="LastSuccessfulCheckAtUtc">UTC timestamp of the last successful readiness check.</param>
/// <param name="LastFailureDetails">Safe, secret-redacted diagnostic message for the latest failure, if any.</param>
/// <param name="OperationalState">The resulting lifecycle state of the instance.</param>
public sealed record InferenceInstanceHealthReport(
    Guid InstanceId,
    ComputeProviderKind Provider,
    string? ProviderResourceId,
    string? GpuType,
    string ModelRepoId,
    string ModelFilename,
    string? NotebookExecutionStatus,
    bool ModelAvailable,
    string RuntimeStatus,
    bool EndpointAvailable,
    string TunnelStatus,
    string AuthenticationStatus,
    bool ModelsEndpointSucceeded,
    string? IdentifiedModelId,
    bool SmokeTestSucceeded,
    double? LatencyMilliseconds,
    DateTimeOffset? LastSuccessfulCheckAtUtc,
    string? LastFailureDetails,
    ProvisioningLifecycleState OperationalState);
