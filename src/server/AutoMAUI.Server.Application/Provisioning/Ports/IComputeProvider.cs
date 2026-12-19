using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Ports;

/// <summary>
/// Provider-agnostic port for provisioning, monitoring, refreshing endpoints, and terminating external GPU or notebook compute resources.
/// </summary>
public interface IComputeProvider
{
    /// <summary>
    /// Gets the compute provider kind implemented by this adapter.
    /// </summary>
    ComputeProviderKind ProviderKind { get; }

    /// <summary>
    /// Provisions a compute resource or executes the Colab inference notebook workflow.
    /// </summary>
    Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Queries the current provider-side status and endpoint metadata for an existing provisioned resource.
    /// </summary>
    Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Refreshes endpoint metadata from the provider when supported (e.g. newly discovered port mapping or tunnel URL).
    /// </summary>
    Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Explicitly terminates the provider compute resource or Colab session.
    /// </summary>
    Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default);
}
