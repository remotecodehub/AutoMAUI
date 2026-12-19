using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Ports;

/// <summary>
/// Persistence port for tracking inference compute provisioning operations and active instances.
/// </summary>
public interface IProvisioningRepository
{
    /// <summary>
    /// Retrieves a provisioning operation by its identifier.
    /// </summary>
    Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all tracked provisioning operations ordered by most recently updated first.
    /// </summary>
    Task<IReadOnlyList<ProvisioningOperation>> ListAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all active (non-failed, non-terminated) provisioning operations.
    /// </summary>
    Task<IReadOnlyList<ProvisioningOperation>> ListActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an active operation matching the given provider and model filename to prevent duplicate provisioning.
    /// </summary>
    Task<ProvisioningOperation?> FindActiveDuplicateAsync(
        ComputeProviderKind provider,
        string modelFilename,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a newly created provisioning operation.
    /// </summary>
    Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists updated state, endpoint, health check, or termination metadata for an existing operation.
    /// </summary>
    Task UpdateAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default);
}
