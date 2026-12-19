using System.Text.Json;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core SQLite repository implementation for custom action manifest registrations,
/// immutable version history, action indexing, and lifecycle audit records.
/// </summary>
/// <param name="dbContext">The database context used for persistence operations.</param>
internal sealed class EfManifestRegistryRepository(AutoMauiDbContext dbContext) : IManifestRegistryRepository
{
    /// <summary>
    /// JSON serializer options for normalized domain metadata columns.
    /// </summary>
    private static readonly JsonSerializerOptions MetadataJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Retrieves a manifest registration and its immutable versions by manifest identifier within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="includeRemoved">Whether removed registrations should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching registration or <see langword="null"/>.</returns>
    public async Task<CustomActionManifestRegistration?> GetByManifestIdAsync(
        string manifestId,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.CustomActionManifests
            .AsNoTracking()
            .Include(static item => item.Versions)
            .Where(item => item.OwnerScope == ownerScope && item.ManifestId == manifestId);

        if (!includeRemoved)
        {
            var removed = (int)ManifestLifecycleStatus.Removed;
            query = query.Where(item => item.Status != removed);
        }

        var entity = await query.SingleOrDefaultAsync(cancellationToken);
        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Retrieves a specific immutable version of a manifest within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="version">The exact SemVer 2.0.0 version string.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching version or <see langword="null"/>.</returns>
    public async Task<RegisteredManifestVersion?> GetVersionAsync(
        string manifestId,
        string version,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.CustomActionManifests
            .AsNoTracking()
            .Where(item => item.OwnerScope == ownerScope && item.ManifestId == manifestId);

        if (!includeRemoved)
        {
            var removed = (int)ManifestLifecycleStatus.Removed;
            query = query.Where(item => item.Status != removed);
        }

        var registrationId = await query.Select(static item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (!registrationId.HasValue)
        {
            return null;
        }

        var versionEntity = await dbContext.CustomActionManifestVersions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                v => v.RegistrationId == registrationId.Value && v.Version == version,
                cancellationToken);

        return versionEntity is null ? null : MapVersionToDomain(versionEntity);
    }

    /// <summary>
    /// Lists all immutable versions of a manifest ordered by ascending SemVer 2.0.0 precedence.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The ordered version list, or <see langword="null"/> if the manifest does not exist.</returns>
    public async Task<IReadOnlyList<RegisteredManifestVersion>?> GetVersionsAsync(
        string manifestId,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.CustomActionManifests
            .AsNoTracking()
            .Where(item => item.OwnerScope == ownerScope && item.ManifestId == manifestId);

        if (!includeRemoved)
        {
            var removed = (int)ManifestLifecycleStatus.Removed;
            query = query.Where(item => item.Status != removed);
        }

        var registrationId = await query.Select(static item => (Guid?)item.Id).SingleOrDefaultAsync(cancellationToken);
        if (!registrationId.HasValue)
        {
            return null;
        }

        var entities = await dbContext.CustomActionManifestVersions
            .AsNoTracking()
            .Where(v => v.RegistrationId == registrationId.Value)
            .ToListAsync(cancellationToken);

        return entities
            .Select(MapVersionToDomain)
            .OrderBy(static v => v.SemanticVersion)
            .ToArray();
    }

    /// <summary>
    /// Lists manifests matching pagination and filtering criteria within an owner scope.
    /// </summary>
    /// <param name="query">The pagination and filter parameters.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A paginated slice of manifest registrations.</returns>
    public async Task<PagedManifestResult> ListAsync(
        ListManifestsQuery query,
        string ownerScope,
        CancellationToken cancellationToken = default)
    {
        var baseQuery = dbContext.CustomActionManifests
            .AsNoTracking()
            .Where(item => item.OwnerScope == ownerScope);

        if (query.Status.HasValue)
        {
            var statusInt = (int)query.Status.Value;
            baseQuery = baseQuery.Where(item => item.Status == statusInt);
        }
        else if (!query.IncludeRemoved)
        {
            var removed = (int)ManifestLifecycleStatus.Removed;
            baseQuery = baseQuery.Where(item => item.Status != removed);
        }

        if (!string.IsNullOrWhiteSpace(query.DistributionType))
        {
            var dist = query.DistributionType.Trim();
            baseQuery = baseQuery.Where(item => item.DistributionType == dist);
        }

        if (!string.IsNullOrWhiteSpace(query.IntegrationFamily))
        {
            var family = query.IntegrationFamily.Trim();
            baseQuery = baseQuery.Where(item =>
                item.IndexedActions.Any(a => a.IntegrationFamily == family && a.ManifestVersion == item.CurrentVersion));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            baseQuery = baseQuery.Where(item =>
                item.ManifestId.ToLower().Contains(term) ||
                item.DisplayName.ToLower().Contains(term) ||
                item.Description.ToLower().Contains(term) ||
                item.Publisher.ToLower().Contains(term));
        }

        var totalCount = await baseQuery.CountAsync(cancellationToken);

        // Fetch matching rows, order in memory because SQLite does not support DateTimeOffset ORDER BY natively.
        var allMatchingIds = await baseQuery
            .Select(static item => new { item.Id, item.UpdatedAtUtc, item.ManifestId })
            .ToListAsync(cancellationToken);

        var pageIds = allMatchingIds
            .OrderByDescending(static x => x.UpdatedAtUtc)
            .ThenBy(static x => x.ManifestId, StringComparer.Ordinal)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(static x => x.Id)
            .ToList();

        if (pageIds.Count == 0)
        {
            return new PagedManifestResult([], totalCount, query.Page, query.PageSize);
        }

        var entities = await dbContext.CustomActionManifests
            .AsNoTracking()
            .Include(static item => item.Versions)
            .Where(item => pageIds.Contains(item.Id))
            .ToListAsync(cancellationToken);

        var orderLookup = pageIds
            .Select(static (id, index) => (id, index))
            .ToDictionary(static pair => pair.id, static pair => pair.index);

        var items = entities
            .OrderBy(entity => orderLookup[entity.Id])
            .Select(MapToDomain)
            .ToArray();

        return new PagedManifestResult(items, totalCount, query.Page, query.PageSize);
    }

    /// <summary>
    /// Checks whether a manifest identifier already exists within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns><see langword="true"/> when already registered in scope.</returns>
    public Task<bool> ExistsAsync(
        string manifestId,
        string ownerScope,
        CancellationToken cancellationToken = default)
    {
        return dbContext.CustomActionManifests
            .AsNoTracking()
            .AnyAsync(item => item.OwnerScope == ownerScope && item.ManifestId == manifestId, cancellationToken);
    }

    /// <summary>
    /// Persists a new manifest registration, initial version, action index rows, and audit entry within a transaction.
    /// </summary>
    /// <param name="registration">The new registration aggregate.</param>
    /// <param name="auditEntry">The registration audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task AddAsync(
        CustomActionManifestRegistration registration,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(auditEntry);

        var latest = registration.LatestVersion;
        var entity = new CustomManifestRegistrationEntity
        {
            Id = registration.Id,
            ManifestId = registration.ManifestId,
            OwnerScope = registration.OwnerScope,
            CurrentVersion = registration.CurrentVersion,
            SchemaVersion = registration.SchemaVersion,
            DisplayName = registration.DisplayName,
            Description = registration.Description,
            Publisher = registration.Publisher,
            PackageId = latest.Package.PackageId,
            DistributionType = latest.Package.DistributionType,
            ExecutionTarget = latest.Package.ExecutionTarget,
            Status = (int)registration.Status,
            ConcurrencyVersion = registration.ConcurrencyVersion,
            CreatedAtUtc = registration.CreatedAtUtc,
            UpdatedAtUtc = registration.UpdatedAtUtc,
            DeactivatedAtUtc = registration.DeactivatedAtUtc,
            RemovedAtUtc = registration.RemovedAtUtc,
            Versions = [MapVersionToEntity(latest)],
            IndexedActions = CreateActionIndexEntities(registration, latest)
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            dbContext.CustomActionManifests.Add(entity);
            dbContext.CustomActionManifestAuditEntries.Add(MapAuditToEntity(auditEntry));
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new ManifestConflictException(
                $"Manifest '{registration.ManifestId}' is already registered in ownership scope '{registration.OwnerScope}'.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Persists a new immutable version and updates registration metadata transactionally with optimistic concurrency enforcement.
    /// </summary>
    /// <param name="registration">The updated registration aggregate.</param>
    /// <param name="newVersion">The new immutable version.</param>
    /// <param name="expectedConcurrencyVersion">The expected prior concurrency version.</param>
    /// <param name="auditEntry">The version update audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task AddVersionAsync(
        CustomActionManifestRegistration registration,
        RegisteredManifestVersion newVersion,
        int expectedConcurrencyVersion,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(newVersion);
        ArgumentNullException.ThrowIfNull(auditEntry);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var entity = await dbContext.CustomActionManifests
                .SingleOrDefaultAsync(item => item.Id == registration.Id, cancellationToken);

            if (entity is null)
            {
                throw new ManifestConflictException($"Manifest '{registration.ManifestId}' no longer exists.");
            }

            if (entity.ConcurrencyVersion != expectedConcurrencyVersion)
            {
                throw new ManifestConflictException(
                    $"Manifest '{registration.ManifestId}' was modified concurrently (expected concurrency version {expectedConcurrencyVersion}, found {entity.ConcurrencyVersion}).");
            }

            entity.CurrentVersion = registration.CurrentVersion;
            entity.SchemaVersion = registration.SchemaVersion;
            entity.DisplayName = registration.DisplayName;
            entity.Description = registration.Description;
            entity.Publisher = registration.Publisher;
            entity.PackageId = newVersion.Package.PackageId;
            entity.DistributionType = newVersion.Package.DistributionType;
            entity.ExecutionTarget = newVersion.Package.ExecutionTarget;
            entity.UpdatedAtUtc = registration.UpdatedAtUtc;
            entity.ConcurrencyVersion = registration.ConcurrencyVersion;

            dbContext.CustomActionManifestVersions.Add(MapVersionToEntity(newVersion));
            dbContext.CustomActionManifestActions.AddRange(CreateActionIndexEntities(registration, newVersion));
            dbContext.CustomActionManifestAuditEntries.Add(MapAuditToEntity(auditEntry));

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new ManifestConflictException(
                $"Manifest '{registration.ManifestId}' was modified concurrently.");
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new ManifestConflictException(
                $"Version '{newVersion.Version}' already exists for manifest '{registration.ManifestId}'.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Persists a lifecycle transition (deactivation or removal) and audit entry transactionally.
    /// </summary>
    /// <param name="registration">The updated registration aggregate.</param>
    /// <param name="expectedConcurrencyVersion">The expected prior concurrency version.</param>
    /// <param name="auditEntry">The lifecycle audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task UpdateLifecycleAsync(
        CustomActionManifestRegistration registration,
        int expectedConcurrencyVersion,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(auditEntry);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var entity = await dbContext.CustomActionManifests
                .SingleOrDefaultAsync(item => item.Id == registration.Id, cancellationToken);

            if (entity is null)
            {
                throw new ManifestConflictException($"Manifest '{registration.ManifestId}' no longer exists.");
            }

            if (entity.ConcurrencyVersion != expectedConcurrencyVersion)
            {
                throw new ManifestConflictException(
                    $"Manifest '{registration.ManifestId}' was modified concurrently (expected concurrency version {expectedConcurrencyVersion}, found {entity.ConcurrencyVersion}).");
            }

            entity.Status = (int)registration.Status;
            entity.UpdatedAtUtc = registration.UpdatedAtUtc;
            entity.DeactivatedAtUtc = registration.DeactivatedAtUtc;
            entity.RemovedAtUtc = registration.RemovedAtUtc;
            entity.ConcurrencyVersion = registration.ConcurrencyVersion;

            dbContext.CustomActionManifestAuditEntries.Add(MapAuditToEntity(auditEntry));

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw new ManifestConflictException(
                $"Manifest '{registration.ManifestId}' was modified concurrently.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            dbContext.ChangeTracker.Clear();
        }
    }

    /// <summary>
    /// Retrieves the audit history for a manifest within an owner scope ordered chronologically.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The ordered list of audit entries.</returns>
    public async Task<IReadOnlyList<ManifestAuditEntry>> GetAuditHistoryAsync(
        string manifestId,
        string ownerScope,
        CancellationToken cancellationToken = default)
    {
        var entries = await dbContext.CustomActionManifestAuditEntries
            .AsNoTracking()
            .Where(e => e.OwnerScope == ownerScope && e.ManifestId == manifestId)
            .ToListAsync(cancellationToken);

        return entries
            .OrderBy(static e => e.OccurredAtUtc)
            .Select(static e => new ManifestAuditEntry(
                e.Id,
                e.RegistrationId,
                e.ManifestId,
                e.OwnerScope,
                e.Action,
                e.Version,
                e.Actor,
                e.OccurredAtUtc,
                e.Details))
            .ToArray();
    }

    /// <summary>
    /// Resolves a registered custom action by action identifier and optional manifest version within an owner scope.
    /// </summary>
    /// <param name="actionId">The stable custom action identifier.</param>
    /// <param name="manifestVersion">Optional exact manifest version; when omitted, resolves against the latest version.</param>
    /// <param name="ownerScope">The normalized owner scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matched <see cref="CustomActionLookupResult"/>, or <see langword="null"/> if not found.</returns>
    public async Task<CustomActionLookupResult?> FindActionAsync(
        string actionId,
        string? manifestVersion,
        string ownerScope,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(actionId))
        {
            return null;
        }

        var normalizedActionId = actionId.Trim();
        var registrationIds = await dbContext.CustomActionManifestActions
            .AsNoTracking()
            .Where(a => a.OwnerScope == ownerScope && a.ActionId == normalizedActionId)
            .Select(static a => a.RegistrationId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (registrationIds.Count == 0)
        {
            return null;
        }

        var registrations = await dbContext.CustomActionManifests
            .AsNoTracking()
            .Include(static r => r.Versions)
            .Where(r => registrationIds.Contains(r.Id))
            .ToListAsync(cancellationToken);

        // Prefer Active registrations first, then Deactivated, then Removed so callers receive accurate status diagnostics.
        var ordered = registrations
            .OrderBy(static r => r.Status)
            .ThenByDescending(static r => r.UpdatedAtUtc);

        foreach (var regEntity in ordered)
        {
            var domainReg = MapToDomain(regEntity);
            RegisteredManifestVersion? targetVersion;

            if (!string.IsNullOrWhiteSpace(manifestVersion))
            {
                targetVersion = domainReg.Versions.FirstOrDefault(
                    v => string.Equals(v.Version, manifestVersion.Trim(), StringComparison.Ordinal));
                if (targetVersion is null)
                {
                    // Return the registration with LatestVersion so caller can report unsupported version explicitly.
                    var latestAction = domainReg.LatestVersion.Actions.FirstOrDefault(
                        a => string.Equals(a.Id, normalizedActionId, StringComparison.OrdinalIgnoreCase));
                    if (latestAction is not null)
                    {
                        return new CustomActionLookupResult(domainReg, domainReg.LatestVersion, latestAction);
                    }

                    continue;
                }
            }
            else
            {
                targetVersion = domainReg.LatestVersion;
            }

            var action = targetVersion.Actions.FirstOrDefault(
                a => string.Equals(a.Id, normalizedActionId, StringComparison.OrdinalIgnoreCase));
            if (action is not null)
            {
                return new CustomActionLookupResult(domainReg, targetVersion, action);
            }
        }

        return null;
    }

    /// <summary>
    /// Maps a persistence registration entity to its domain aggregate.
    /// </summary>
    /// <param name="entity">The persistence entity.</param>
    /// <returns>The rehydrated domain aggregate.</returns>
    private static CustomActionManifestRegistration MapToDomain(CustomManifestRegistrationEntity entity)
    {
        var versions = entity.Versions.Select(MapVersionToDomain);
        return CustomActionManifestRegistration.Rehydrate(
            entity.Id,
            entity.ManifestId,
            entity.OwnerScope,
            (ManifestLifecycleStatus)entity.Status,
            entity.ConcurrencyVersion,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            entity.DeactivatedAtUtc,
            entity.RemovedAtUtc,
            versions);
    }

    /// <summary>
    /// Maps a persistence version entity to its immutable domain model.
    /// </summary>
    /// <param name="entity">The persistence version entity.</param>
    /// <returns>The domain version model.</returns>
    private static RegisteredManifestVersion MapVersionToDomain(CustomManifestVersionEntity entity)
    {
        var package = JsonSerializer.Deserialize<ManifestPackageMetadata>(entity.PackageJson, MetadataJsonOptions)
            ?? throw new InvalidOperationException("Persisted package metadata JSON could not be deserialized.");
        var compatibility = JsonSerializer.Deserialize<ManifestCompatibilityMetadata>(entity.CompatibilityJson, MetadataJsonOptions)
            ?? throw new InvalidOperationException("Persisted compatibility metadata JSON could not be deserialized.");
        var dependencies = JsonSerializer.Deserialize<List<ManifestDependencyMetadata>>(entity.DependenciesJson, MetadataJsonOptions)
            ?? [];
        var actions = JsonSerializer.Deserialize<List<ManifestActionDescriptor>>(entity.ActionsJson, MetadataJsonOptions)
            ?? [];
        var deprecation = string.IsNullOrWhiteSpace(entity.DeprecationJson)
            ? null
            : JsonSerializer.Deserialize<ManifestDeprecationMetadata>(entity.DeprecationJson, MetadataJsonOptions);

        return new RegisteredManifestVersion(
            entity.Id,
            entity.RegistrationId,
            entity.ManifestId,
            entity.Version,
            entity.SchemaVersion,
            entity.Format,
            entity.DisplayName,
            entity.Description,
            entity.Publisher,
            entity.License,
            entity.HomepageUrl,
            package,
            compatibility,
            dependencies,
            actions,
            deprecation,
            entity.RawManifestJson,
            entity.ValidatedByRootManifestVersion,
            entity.RegisteredAtUtc,
            entity.RegisteredBy);
    }

    /// <summary>
    /// Maps an immutable domain version to its persistence entity.
    /// </summary>
    /// <param name="version">The domain version.</param>
    /// <returns>The persistence entity.</returns>
    private static CustomManifestVersionEntity MapVersionToEntity(RegisteredManifestVersion version)
    {
        return new CustomManifestVersionEntity
        {
            Id = version.Id,
            RegistrationId = version.RegistrationId,
            ManifestId = version.ManifestId,
            Version = version.Version,
            SchemaVersion = version.SchemaVersion,
            Format = version.Format,
            DisplayName = version.DisplayName,
            Description = version.Description,
            Publisher = version.Publisher,
            License = version.License,
            HomepageUrl = version.HomepageUrl,
            PackageJson = JsonSerializer.Serialize(version.Package, MetadataJsonOptions),
            CompatibilityJson = JsonSerializer.Serialize(version.Compatibility, MetadataJsonOptions),
            DependenciesJson = JsonSerializer.Serialize(version.Dependencies, MetadataJsonOptions),
            ActionsJson = JsonSerializer.Serialize(version.Actions, MetadataJsonOptions),
            DeprecationJson = version.Deprecation is null
                ? null
                : JsonSerializer.Serialize(version.Deprecation, MetadataJsonOptions),
            RawManifestJson = version.RawManifestJson,
            ValidatedByRootManifestVersion = version.ValidatedByRootManifestVersion,
            RegisteredAtUtc = version.RegisteredAtUtc,
            RegisteredBy = version.RegisteredBy
        };
    }

    /// <summary>
    /// Creates normalized searchable action index entities for every action declared in a manifest version.
    /// </summary>
    /// <param name="registration">The owning registration.</param>
    /// <param name="version">The manifest version.</param>
    /// <returns>A list of action index entities.</returns>
    private static List<CustomManifestActionIndexEntity> CreateActionIndexEntities(
        CustomActionManifestRegistration registration,
        RegisteredManifestVersion version)
    {
        return version.Actions
            .Select(action => new CustomManifestActionIndexEntity
            {
                Id = Guid.NewGuid(),
                RegistrationId = registration.Id,
                OwnerScope = registration.OwnerScope,
                ManifestId = registration.ManifestId,
                ManifestVersion = version.Version,
                ActionId = action.Id,
                IntegrationFamily = action.IntegrationFamily,
                ExecutionTarget = action.ExecutionTarget,
                IsDeprecated = (version.Deprecation?.IsDeprecated ?? false) || (action.Deprecation?.IsDeprecated ?? false)
            })
            .ToList();
    }

    /// <summary>
    /// Maps a domain audit entry to its persistence entity.
    /// </summary>
    /// <param name="audit">The domain audit entry.</param>
    /// <returns>The persistence audit entity.</returns>
    private static CustomManifestAuditEntity MapAuditToEntity(ManifestAuditEntry audit)
    {
        return new CustomManifestAuditEntity
        {
            Id = audit.Id,
            RegistrationId = audit.RegistrationId,
            ManifestId = audit.ManifestId,
            OwnerScope = audit.OwnerScope,
            Action = audit.Action,
            Version = audit.Version,
            Actor = audit.Actor,
            OccurredAtUtc = audit.OccurredAtUtc,
            Details = audit.Details
        };
    }

    /// <summary>
    /// Determines whether an EF Core update exception was caused by a SQLite unique constraint violation.
    /// </summary>
    /// <param name="exception">The database update exception.</param>
    /// <returns><see langword="true"/> for SQLite constraint violations (error code 19).</returns>
    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqliteException sqliteException &&
               sqliteException.SqliteErrorCode == 19;
    }
}
