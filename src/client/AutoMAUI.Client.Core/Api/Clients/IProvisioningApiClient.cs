using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>
/// Provides typed HTTP access to <c>/api/v1/provision</c> for GPU compute provisioning,
/// instance lifecycle management, health checks, and opt-in administrative configuration status.
/// </summary>
public interface IProvisioningApiClient
{
    /// <summary>Lists registered compute providers and capabilities via <c>GET /api/v1/provision/providers</c>.</summary>
    Task<ApiResult<IReadOnlyList<ComputeProviderCapabilityMetadata>>> ListProvidersAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Initiates provisioning via <c>POST /api/v1/provision</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> ProvisionAsync(
        ProvisionInferenceRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Lists tracked instances via <c>GET /api/v1/provision/instances</c>.</summary>
    Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListInstancesAsync(
        bool includeArchived = false,
        CancellationToken cancellationToken = default);

    /// <summary>Lists active instances via <c>GET /api/v1/provision/instances/active</c>.</summary>
    Task<ApiResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListActiveInstancesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves a single instance via <c>GET /api/v1/provision/instances/{instanceId}</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> GetInstanceAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves Google Colab notebook execution/session status via <c>GET /api/v1/provision/instances/{instanceId}/colab</c>.</summary>
    Task<ApiResult<ColabNotebookStatusResponse>> GetColabStatusAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves the active ready endpoint via <c>GET /api/v1/provision/endpoint</c>.</summary>
    Task<ApiResult<CurrentInferenceEndpointResponse>> GetCurrentEndpointAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Executes an aggregate health sweep via <c>GET /api/v1/provision/health</c>.</summary>
    Task<ApiResult<AggregateInferenceHealthReport>> CheckHealthAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves the latest cached aggregate health report via <c>GET /api/v1/provision/health/latest</c>.</summary>
    Task<ApiResult<AggregateInferenceHealthReport>> GetLatestHealthAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Executes a per-instance health check via <c>GET /api/v1/provision/instances/{instanceId}/health</c>.</summary>
    Task<ApiResult<InferenceInstanceHealthReport>> CheckInstanceHealthAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Explicitly terminates an instance via <c>POST /api/v1/provision/instances/{instanceId}/terminate</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> TerminateAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Retries a failed instance via <c>POST /api/v1/provision/instances/{instanceId}/retry</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> RetryAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Refreshes endpoint metadata via <c>POST /api/v1/provision/instances/{instanceId}/refresh-endpoint</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> RefreshEndpointAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Connects AutoMAUI inference routing to an active instance via <c>POST /api/v1/provision/instances/{instanceId}/connect</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> ConnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Locally disconnects an active instance without terminating it via <c>POST /api/v1/provision/instances/{instanceId}/disconnect</c>.</summary>
    Task<ApiResult<ProvisionedInstanceResponse>> DisconnectAsync(
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>Safely archives a local historical instance record via <c>POST /api/v1/provision/instances/{instanceId}/archive</c>.</summary>
    Task<ApiResult<ArchiveInstanceResult>> ArchiveAsync(
        Guid instanceId,
        bool forceLocalRemoval = false,
        CancellationToken cancellationToken = default);

    /// <summary>Reconciles stale, orphaned, or failed instance records via <c>POST /api/v1/provision/reconcile</c>.</summary>
    Task<ApiResult<ReconcileInstancesReport>> ReconcileAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves secret-free configuration status metadata via <c>GET /api/v1/provision/admin/config</c>.
    /// </summary>
    /// <param name="adminKey">The bootstrap administrative key sent in <c>X-AutoMAUI-Admin-Key</c>.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    Task<ApiResult<AdminConfigurationStatusResponse>> GetAdminConfigurationStatusAsync(
        string adminKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits write-only provider secrets and runtime defaults via <c>PUT /api/v1/provision/admin/config</c>.
    /// </summary>
    /// <param name="adminKey">The bootstrap administrative key sent in <c>X-AutoMAUI-Admin-Key</c>.</param>
    /// <param name="request">The write-only configuration update payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    Task<ApiResult<AdminConfigurationStatusResponse>> UpdateAdminConfigurationAsync(
        string adminKey,
        UpdateAdminConfigurationRequest request,
        CancellationToken cancellationToken = default);
}
