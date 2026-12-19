using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core repository implementation for workflow definitions and immutable revisions.
/// </summary>
/// <param name="dbContext">The database context used for persistence operations.</param>
internal sealed class EfWorkflowRepository(AutoMauiDbContext dbContext) : IWorkflowRepository
{
    /// <summary>
    /// Retrieves a workflow definition and its revision history by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching <see cref="WorkflowDefinition"/>, or <see langword="null"/> if not found.</returns>
    public async Task<WorkflowDefinition?> GetByIdAsync(WorkflowId id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.Workflows
            .AsNoTracking()
            .Include(static workflow => workflow.Revisions)
            .SingleOrDefaultAsync(workflow => workflow.Id == id.Value, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Lists all persisted workflow definitions ordered by most recently updated first.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of workflow definitions.</returns>
    public async Task<IReadOnlyList<WorkflowDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        var entities = await dbContext.Workflows
            .AsNoTracking()
            .Include(static workflow => workflow.Revisions)
            .ToListAsync(cancellationToken);

        return entities
            .OrderByDescending(static workflow => workflow.UpdatedAtUtc)
            .ThenBy(static workflow => workflow.Name, StringComparer.OrdinalIgnoreCase)
            .Select(MapToDomain)
            .ToArray();
    }

    /// <summary>
    /// Retrieves all immutable revisions for a workflow ordered ascending by revision number.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of revisions, or <see langword="null"/> if the workflow does not exist.</returns>
    public async Task<IReadOnlyList<WorkflowRevision>?> GetRevisionsAsync(
        WorkflowId id,
        CancellationToken cancellationToken = default)
    {
        var exists = await dbContext.Workflows
            .AsNoTracking()
            .AnyAsync(workflow => workflow.Id == id.Value, cancellationToken);

        if (!exists)
        {
            return null;
        }

        var revisions = await dbContext.WorkflowRevisions
            .AsNoTracking()
            .Where(revision => revision.WorkflowDefinitionId == id.Value)
            .OrderBy(static revision => revision.RevisionNumber)
            .ToListAsync(cancellationToken);

        return revisions.Select(MapRevisionToDomain).ToArray();
    }

    /// <summary>
    /// Determines whether another workflow already uses the specified name (case-insensitive).
    /// </summary>
    /// <param name="name">The workflow name to check.</param>
    /// <param name="excludeId">An optional workflow identifier to exclude from the check.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns><see langword="true"/> if a conflicting workflow name exists; otherwise <see langword="false"/>.</returns>
    public Task<bool> ExistsByNameAsync(
        string name,
        WorkflowId? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = WorkflowDomainValidator.NormalizeName(name);

        var query = dbContext.Workflows
            .AsNoTracking()
            .Where(workflow => workflow.NormalizedName == normalizedName);

        if (excludeId.HasValue)
        {
            var excludedValue = excludeId.Value.Value;
            query = query.Where(workflow => workflow.Id != excludedValue);
        }

        return query.AnyAsync(cancellationToken);
    }

    /// <summary>
    /// Persists a newly created workflow definition and its initial revision.
    /// </summary>
    /// <param name="workflow">The workflow definition to persist.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task AddAsync(WorkflowDefinition workflow, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);

        var entity = new WorkflowDefinitionEntity
        {
            Id = workflow.Id.Value,
            Name = workflow.Name,
            NormalizedName = WorkflowDomainValidator.NormalizeName(workflow.Name),
            Description = workflow.Description,
            Status = (int)workflow.Status,
            CurrentRevisionNumber = workflow.CurrentRevisionNumber,
            CreatedAtUtc = workflow.CreatedAtUtc,
            UpdatedAtUtc = workflow.UpdatedAtUtc,
            Revisions = workflow.Revisions.Select(MapRevisionToEntity).ToList()
        };

        dbContext.Workflows.Add(entity);

        await SaveWithConflictTranslationAsync(
            $"A workflow named '{workflow.Name}' already exists.",
            cancellationToken);
    }

    /// <summary>
    /// Persists a workflow metadata update together with a newly appended immutable revision.
    /// </summary>
    /// <param name="workflow">The updated workflow aggregate.</param>
    /// <param name="newRevision">The newly created revision to append.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task AddRevisionAsync(
        WorkflowDefinition workflow,
        WorkflowRevision newRevision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(newRevision);

        var entity = await dbContext.Workflows
            .SingleOrDefaultAsync(item => item.Id == workflow.Id.Value, cancellationToken);

        if (entity is null)
        {
            throw new WorkflowConflictException($"Workflow '{workflow.Id}' no longer exists.");
        }

        entity.Name = workflow.Name;
        entity.NormalizedName = WorkflowDomainValidator.NormalizeName(workflow.Name);
        entity.Description = workflow.Description;
        entity.Status = (int)workflow.Status;
        entity.CurrentRevisionNumber = workflow.CurrentRevisionNumber;
        entity.UpdatedAtUtc = workflow.UpdatedAtUtc;

        dbContext.WorkflowRevisions.Add(MapRevisionToEntity(newRevision));

        await SaveWithConflictTranslationAsync(
            $"Updating workflow '{workflow.Id}' conflicted with an existing workflow name or revision.",
            cancellationToken);
    }

    /// <summary>
    /// Saves pending context changes and translates database uniqueness violations into <see cref="WorkflowConflictException"/>.
    /// </summary>
    /// <param name="conflictMessage">The safe message to attach on conflict.</param>
    /// <param name="cancellationToken">A token that cancels saving changes.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    private async Task SaveWithConflictTranslationAsync(string conflictMessage, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            dbContext.ChangeTracker.Clear();
            throw new WorkflowConflictException(conflictMessage, exception);
        }
    }

    /// <summary>
    /// Determines whether an EF Core <see cref="DbUpdateException"/> represents a SQLite constraint violation.
    /// </summary>
    /// <param name="exception">The database update exception to inspect.</param>
    /// <returns><see langword="true"/> when caused by a uniqueness constraint; otherwise <see langword="false"/>.</returns>
    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqliteException sqliteException &&
            sqliteException.SqliteErrorCode == 19;
    }

    /// <summary>
    /// Maps a persisted workflow entity and its revisions to a domain <see cref="WorkflowDefinition"/>.
    /// </summary>
    /// <param name="entity">The persistence entity.</param>
    /// <returns>The rehydrated domain aggregate.</returns>
    private static WorkflowDefinition MapToDomain(WorkflowDefinitionEntity entity)
    {
        var revisions = entity.Revisions
            .OrderBy(static revision => revision.RevisionNumber)
            .Select(MapRevisionToDomain)
            .ToArray();

        return WorkflowDefinition.Rehydrate(
            new WorkflowId(entity.Id),
            entity.Name,
            entity.Description,
            (WorkflowStatus)entity.Status,
            entity.CurrentRevisionNumber,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            revisions);
    }

    /// <summary>
    /// Maps a persisted revision entity to an immutable domain <see cref="WorkflowRevision"/>.
    /// </summary>
    /// <param name="entity">The persistence revision entity.</param>
    /// <returns>The rehydrated domain revision.</returns>
    private static WorkflowRevision MapRevisionToDomain(WorkflowRevisionEntity entity)
    {
        return WorkflowRevision.Rehydrate(
            new WorkflowRevisionId(entity.Id),
            new WorkflowId(entity.WorkflowDefinitionId),
            entity.RevisionNumber,
            entity.Name,
            entity.Description,
            WorkflowStepSerializer.Deserialize(entity.StepsJson),
            entity.CreatedAtUtc);
    }

    /// <summary>
    /// Maps a domain <see cref="WorkflowRevision"/> to a persistence entity.
    /// </summary>
    /// <param name="revision">The domain revision.</param>
    /// <returns>The persistence revision entity.</returns>
    private static WorkflowRevisionEntity MapRevisionToEntity(WorkflowRevision revision)
    {
        return new WorkflowRevisionEntity
        {
            Id = revision.Id.Value,
            WorkflowDefinitionId = revision.WorkflowId.Value,
            RevisionNumber = revision.RevisionNumber,
            Name = revision.Name,
            Description = revision.Description,
            StepsJson = WorkflowStepSerializer.Serialize(revision.Steps),
            CreatedAtUtc = revision.CreatedAtUtc
        };
    }
}
