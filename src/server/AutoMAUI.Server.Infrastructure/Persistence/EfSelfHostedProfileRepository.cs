using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Domain.Inference;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core SQLite repository for self-hosted OpenAI-compatible inference profiles.
/// </summary>
/// <param name="dbContext">The AutoMAUI database context.</param>
internal sealed class EfSelfHostedProfileRepository(AutoMauiDbContext dbContext) : ISelfHostedProfileRepository
{
    /// <inheritdoc />
    public async Task<SelfHostedInferenceProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.SelfHostedInferenceProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <inheritdoc />
    public async Task<SelfHostedInferenceProfile?> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.SelfHostedInferenceProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(static e => e.IsActive, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SelfHostedInferenceProfile>> ListAsync(CancellationToken cancellationToken = default)
    {
        var entities = await dbContext.SelfHostedInferenceProfiles
            .AsNoTracking()
            .OrderBy(static e => e.Name)
            .ToListAsync(cancellationToken);

        return entities.Select(MapToDomain).ToArray();
    }

    /// <inheritdoc />
    public Task<bool> ExistsByNameAsync(string name, Guid? excludeId = null, CancellationToken cancellationToken = default)
    {
        var normalized = name.Trim().ToUpperInvariant();
        return dbContext.SelfHostedInferenceProfiles
            .AsNoTracking()
            .AnyAsync(
                e => e.NormalizedName == normalized && (!excludeId.HasValue || e.Id != excludeId.Value),
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddAsync(SelfHostedInferenceProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        dbContext.SelfHostedInferenceProfiles.Add(MapToEntity(profile));
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <inheritdoc />
    public async Task UpdateAsync(SelfHostedInferenceProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var entity = await dbContext.SelfHostedInferenceProfiles
            .SingleOrDefaultAsync(e => e.Id == profile.Id, cancellationToken);

        if (entity is null)
        {
            dbContext.SelfHostedInferenceProfiles.Add(MapToEntity(profile));
        }
        else
        {
            entity.Name = profile.Name;
            entity.NormalizedName = profile.Name.ToUpperInvariant();
            entity.BackendKind = (int)profile.BackendKind;
            entity.BaseUrl = profile.BaseUrl;
            entity.AllowPrivateNetwork = profile.AllowPrivateNetwork;
            entity.RequiresApiKey = profile.RequiresApiKey;
            entity.SecretReference = profile.SecretReference;
            entity.DiscoveredModelId = profile.DiscoveredModelId;
            entity.Status = (int)profile.Status;
            entity.IsActive = profile.IsActive;
            entity.LastValidatedAtUtc = profile.LastValidatedAtUtc;
            entity.LastHealthCheckAtUtc = profile.LastHealthCheckAtUtc;
            entity.LastErrorCode = profile.LastErrorCode;
            entity.LastErrorMessage = profile.LastErrorMessage;
            entity.UpdatedAtUtc = profile.UpdatedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.SelfHostedInferenceProfiles
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (entity is not null)
        {
            dbContext.SelfHostedInferenceProfiles.Remove(entity);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
        }
    }

    /// <summary>Maps a persistence entity to the domain aggregate.</summary>
    private static SelfHostedInferenceProfile MapToDomain(SelfHostedInferenceProfileEntity e) =>
        SelfHostedInferenceProfile.Rehydrate(
            e.Id,
            e.Name,
            (SelfHostedBackendKind)e.BackendKind,
            e.BaseUrl,
            e.AllowPrivateNetwork,
            e.RequiresApiKey,
            e.SecretReference,
            e.DiscoveredModelId,
            (SelfHostedProfileStatus)e.Status,
            e.IsActive,
            e.LastValidatedAtUtc,
            e.LastHealthCheckAtUtc,
            e.LastErrorCode,
            e.LastErrorMessage,
            e.CreatedAtUtc,
            e.UpdatedAtUtc);

    /// <summary>Maps a domain aggregate to a persistence entity.</summary>
    private static SelfHostedInferenceProfileEntity MapToEntity(SelfHostedInferenceProfile p) =>
        new()
        {
            Id = p.Id,
            Name = p.Name,
            NormalizedName = p.Name.ToUpperInvariant(),
            BackendKind = (int)p.BackendKind,
            BaseUrl = p.BaseUrl,
            AllowPrivateNetwork = p.AllowPrivateNetwork,
            RequiresApiKey = p.RequiresApiKey,
            SecretReference = p.SecretReference,
            DiscoveredModelId = p.DiscoveredModelId,
            Status = (int)p.Status,
            IsActive = p.IsActive,
            LastValidatedAtUtc = p.LastValidatedAtUtc,
            LastHealthCheckAtUtc = p.LastHealthCheckAtUtc,
            LastErrorCode = p.LastErrorCode,
            LastErrorMessage = p.LastErrorMessage,
            CreatedAtUtc = p.CreatedAtUtc,
            UpdatedAtUtc = p.UpdatedAtUtc
        };
}
