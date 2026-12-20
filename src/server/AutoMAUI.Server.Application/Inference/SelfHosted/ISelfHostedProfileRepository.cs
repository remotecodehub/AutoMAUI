using AutoMAUI.Server.Domain.Inference;

namespace AutoMAUI.Server.Application.Inference.SelfHosted;

/// <summary>Persistence port for self-hosted inference profiles.</summary>
public interface ISelfHostedProfileRepository
{
    /// <summary>Retrieves a profile by identifier.</summary>
    Task<SelfHostedInferenceProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Retrieves the currently active connected self-hosted profile, if any.</summary>
    Task<SelfHostedInferenceProfile?> GetActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists all configured self-hosted profiles ordered by name.</summary>
    Task<IReadOnlyList<SelfHostedInferenceProfile>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Checks whether a profile with the given name already exists (optionally excluding an ID).</summary>
    Task<bool> ExistsByNameAsync(string name, Guid? excludeId = null, CancellationToken cancellationToken = default);

    /// <summary>Persists a new profile.</summary>
    Task AddAsync(SelfHostedInferenceProfile profile, CancellationToken cancellationToken = default);

    /// <summary>Persists updates to an existing profile.</summary>
    Task UpdateAsync(SelfHostedInferenceProfile profile, CancellationToken cancellationToken = default);

    /// <summary>Deletes a profile by identifier.</summary>
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
