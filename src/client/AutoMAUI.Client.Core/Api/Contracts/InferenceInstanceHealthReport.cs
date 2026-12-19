namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Comprehensive health check report for a single configured or active inference instance.
/// </summary>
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
