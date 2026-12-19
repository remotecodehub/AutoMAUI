using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core SQLite repository for multi-account <see cref="ProviderAccountProfile"/> records.
/// </summary>
/// <param name="dbContext">AutoMAUI database context.</param>
internal sealed class EfProviderProfileRepository(AutoMauiDbContext dbContext) : IProviderProfileRepository
{
    /// <summary>
    /// Adds a new provider account profile.
    /// </summary>
    public async Task AddAsync(ProviderAccountProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        dbContext.ProviderAccountProfiles.Add(MapToEntity(profile));
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Updates an existing provider account profile.
    /// </summary>
    public async Task UpdateAsync(ProviderAccountProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var entity = await dbContext.ProviderAccountProfiles
            .SingleOrDefaultAsync(e => e.Id == profile.Id, cancellationToken);

        if (entity is null)
        {
            dbContext.ProviderAccountProfiles.Add(MapToEntity(profile));
        }
        else
        {
            entity.Name = profile.DisplayName;
            entity.AccountLabel = profile.AccountIdentifier;
            entity.SecretReference = profile.SecretReference;
            entity.ProviderMetadataJson = profile.NonSecretConfigJson;
            entity.IsDefault = profile.IsDefault;
            entity.IsEnabled = profile.IsEnabled;
            entity.UpdatedAtUtc = profile.UpdatedAtUtc;
            entity.LastUsedAtUtc = profile.LastUsedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Deletes a provider account profile while leaving historical <c>ProvisionedInferenceInstances</c> records intact.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.ProviderAccountProfiles
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (entity is null)
        {
            return;
        }

        dbContext.ProviderAccountProfiles.Remove(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Retrieves a provider account profile by identifier.
    /// </summary>
    public async Task<ProviderAccountProfile?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.ProviderAccountProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Lists all configured provider account profiles, optionally filtered by provider.
    /// </summary>
    public async Task<IReadOnlyList<ProviderAccountProfile>> ListAsync(
        ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<ProviderAccountProfileEntity> query = dbContext.ProviderAccountProfiles.AsNoTracking();
        if (provider.HasValue)
        {
            var providerInt = (int)provider.Value;
            query = query.Where(e => e.Provider == providerInt);
        }

        var entities = await query.ToListAsync(cancellationToken);
        return entities
            .OrderBy(static e => e.Provider)
            .ThenByDescending(static e => e.IsDefault)
            .ThenBy(static e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select(MapToDomain)
            .ToArray();
    }

    /// <summary>
    /// Finds the explicitly configured enabled default profile for a provider, if any.
    /// </summary>
    public async Task<ProviderAccountProfile?> GetDefaultForProviderAsync(
        ComputeProviderKind provider,
        CancellationToken cancellationToken = default)
    {
        var providerInt = (int)provider;
        var entity = await dbContext.ProviderAccountProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                e => e.Provider == providerInt && e.IsDefault && e.IsEnabled,
                cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Checks whether a profile with the given provider and name already exists.
    /// </summary>
    public async Task<bool> ExistsByNameAsync(
        ComputeProviderKind provider,
        string name,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var providerInt = (int)provider;
        var normalized = name.Trim();
        var candidates = await dbContext.ProviderAccountProfiles
            .AsNoTracking()
            .Where(e => e.Provider == providerInt)
            .Select(static e => new { e.Id, e.Name })
            .ToListAsync(cancellationToken);

        return candidates.Any(c =>
            (!excludeId.HasValue || c.Id != excludeId.Value) &&
            string.Equals(c.Name, normalized, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Maps a persistence entity to the domain model.
    /// </summary>
    private static ProviderAccountProfile MapToDomain(ProviderAccountProfileEntity e)
    {
        return ProviderAccountProfile.Rehydrate(
            e.Id,
            (ComputeProviderKind)e.Provider,
            e.Name,
            e.AccountLabel,
            e.IsEnabled,
            e.IsDefault,
            e.ProviderMetadataJson ?? "{}",
            e.SecretReference ?? string.Empty,
            e.CreatedAtUtc,
            e.UpdatedAtUtc,
            e.LastUsedAtUtc);
    }

    /// <summary>
    /// Maps a domain model to a persistence entity.
    /// </summary>
    private static ProviderAccountProfileEntity MapToEntity(ProviderAccountProfile profile)
    {
        return new ProviderAccountProfileEntity
        {
            Id = profile.Id,
            Provider = (int)profile.Provider,
            Name = profile.DisplayName,
            AccountLabel = profile.AccountIdentifier,
            SecretReference = profile.SecretReference,
            ProviderMetadataJson = profile.NonSecretConfigJson,
            IsDefault = profile.IsDefault,
            IsEnabled = profile.IsEnabled,
            CreatedAtUtc = profile.CreatedAtUtc,
            UpdatedAtUtc = profile.UpdatedAtUtc,
            LastUsedAtUtc = profile.LastUsedAtUtc
        };
    }
}
