using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning;

/// <summary>
/// Application service orchestrating external GPU and Colab notebook inference provisioning,
/// instance monitoring, comprehensive multi-provider health checks, endpoint refresh, retry, and termination.
/// </summary>
public interface IInferenceProvisioningService
{
    /// <summary>
    /// Validates and initiates provisioning on the selected compute provider, preventing duplicate active provisioning.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> ProvisionAsync(
        ProvisionInferenceCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists tracked inference instances across all providers (excluding archived records by default).
    /// </summary>
    Task<IReadOnlyList<ProvisioningOperation>> ListInstancesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists tracked inference instances, optionally including archived historical records.
    /// </summary>
    Task<IReadOnlyList<ProvisioningOperation>> ListInstancesAsync(bool includeArchived, CancellationToken cancellationToken = default) =>
        ListInstancesAsync(cancellationToken);

    /// <summary>
    /// Connects a ready instance as the authoritative active inference endpoint, disconnecting any other active endpoint.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> ConnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Disconnects an active instance locally from inference routing without terminating the remote compute resource.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> DisconnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely archives a failed, terminated, completed, or stale local instance record while preserving audit history.
    /// Clearly indicates when remote cleanup could not be verified.
    /// </summary>
    Task<ApplicationResult<ArchiveInstanceResult>> ArchiveAsync(
        Guid instanceId,
        bool forceWhenRemoteUnreachable = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reconciles stale, orphaned, and failed instance records against provider status and lifecycle timeouts.
    /// </summary>
    Task<ReconcileInstancesReport> ReconcileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists currently active (non-failed, non-terminated) inference instances.
    /// </summary>
    Task<IReadOnlyList<ProvisioningOperation>> ListActiveInstancesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves detailed state for a specific provisioning operation / instance.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> GetInstanceAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queries Colab-specific notebook execution and session status for a Colab provisioning operation
    /// without triggering re-provisioning.
    /// </summary>
    Task<ApplicationResult<ComputeInstanceStatusResult>> GetColabStatusAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the current active, ready inference endpoint (preferring the most recently ready instance).
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> GetCurrentReadyEndpointAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes comprehensive, independent readiness checks across all active/configured inference instances.
    /// </summary>
    Task<AggregateInferenceHealthReport> CheckHealthAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a comprehensive readiness check for a single inference instance.
    /// </summary>
    Task<ApplicationResult<InferenceInstanceHealthReport>> CheckInstanceHealthAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the most recently computed aggregate inference health report, or <see langword="null"/> if none has run yet.
    /// </summary>
    AggregateInferenceHealthReport? GetLatestHealthReport();

    /// <summary>
    /// Explicitly terminates a provisioned compute resource or Colab session.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> TerminateAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Safely retries a failed or unhealthy provisioning operation.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> RetryAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Refreshes provider-side status and endpoint discovery for an active instance.
    /// </summary>
    Task<ApplicationResult<ProvisioningOperation>> RefreshEndpointAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns capability, billing-tier, and limitation metadata for all registered compute providers.
    /// </summary>
    IReadOnlyList<ComputeProviderCapabilityMetadata> GetProviderCapabilities();
}
