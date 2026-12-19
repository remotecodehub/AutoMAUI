using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Application.Provisioning.Ports;

/// <summary>
/// Persistence port for multi-account <see cref="ProviderAccountProfile"/> entities.
/// </summary>
public interface IProviderProfileRepository
{
    /// <summary>
    /// Adds a new provider account profile.
    /// </summary>
    Task AddAsync(ProviderAccountProfile profile, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing provider account profile.
    /// </summary>
    Task UpdateAsync(ProviderAccountProfile profile, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a provider account profile without modifying historical provisioning operations.
    /// </summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a provider account profile by identifier.
    /// </summary>
    Task<ProviderAccountProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all provider account profiles, optionally filtered by compute provider.
    /// </summary>
    Task<IReadOnlyList<ProviderAccountProfile>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an enabled default profile for the specified provider, if one is explicitly configured.
    /// </summary>
    Task<ProviderAccountProfile?> GetDefaultForProviderAsync(
        ComputeProviderKind provider,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a profile with the given provider and name already exists (optionally excluding one profile ID).
    /// </summary>
    Task<bool> ExistsByNameAsync(
        ComputeProviderKind provider,
        string name,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default);
}
