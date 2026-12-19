using System.Text.Json;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core repository implementation for workflow execution records.
/// </summary>
/// <param name="dbContext">The database context used for persistence operations.</param>
internal sealed class EfWorkflowExecutionRepository(AutoMauiDbContext dbContext) : IWorkflowExecutionRepository
{
    /// <summary>
    /// Retrieves an execution record by its identifier.
    /// </summary>
    /// <param name="id">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching <see cref="WorkflowExecutionRecord"/>, or <see langword="null"/> if not found.</returns>
    public async Task<WorkflowExecutionRecord?> GetByIdAsync(
        WorkflowExecutionId id,
        CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.WorkflowExecutions
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == id.Value, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Lists all execution records associated with a workflow definition, ordered newest first.
    /// </summary>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of execution records.</returns>
    public async Task<IReadOnlyList<WorkflowExecutionRecord>> ListByWorkflowIdAsync(
        WorkflowId workflowId,
        CancellationToken cancellationToken = default)
    {
        var entities = await dbContext.WorkflowExecutions
            .AsNoTracking()
            .Where(item => item.WorkflowDefinitionId == workflowId.Value)
            .ToListAsync(cancellationToken);

        return entities
            .OrderByDescending(static item => item.CreatedAtUtc)
            .ThenByDescending(static item => item.RevisionNumber)
            .Select(MapToDomain)
            .ToArray();
    }

    /// <summary>
    /// Persists a newly created execution record.
    /// </summary>
    /// <param name="execution">The execution record to persist.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task AddAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(execution);

        var entity = new WorkflowExecutionEntity
        {
            Id = execution.Id.Value,
            WorkflowDefinitionId = execution.WorkflowId.Value,
            WorkflowRevisionId = execution.WorkflowRevisionId.Value,
            RevisionNumber = execution.RevisionNumber,
            Status = (int)execution.Status,
            RuntimeInstanceId = execution.RuntimeInstanceId,
            CreatedAtUtc = execution.CreatedAtUtc,
            StartedAtUtc = execution.StartedAtUtc,
            CompletedAtUtc = execution.CompletedAtUtc,
            FailureMessage = execution.FailureMessage,
            OutputsJson = SerializeOutputs(execution.Outputs)
        };

        dbContext.WorkflowExecutions.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Persists updated lifecycle state, correlation ID, timestamps, and failure diagnostics for an execution record.
    /// </summary>
    /// <param name="execution">The updated execution record.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    public async Task UpdateAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(execution);

        var entity = await dbContext.WorkflowExecutions
            .SingleOrDefaultAsync(item => item.Id == execution.Id.Value, cancellationToken);

        if (entity is null)
        {
            throw new WorkflowConflictException($"Workflow execution '{execution.Id}' no longer exists.");
        }

        entity.Status = (int)execution.Status;
        entity.RuntimeInstanceId = execution.RuntimeInstanceId;
        entity.StartedAtUtc = execution.StartedAtUtc;
        entity.CompletedAtUtc = execution.CompletedAtUtc;
        entity.FailureMessage = execution.FailureMessage;
        entity.OutputsJson = SerializeOutputs(execution.Outputs);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Maps a persisted execution entity to a domain <see cref="WorkflowExecutionRecord"/>.
    /// </summary>
    /// <param name="entity">The persistence entity.</param>
    /// <returns>The rehydrated domain execution record.</returns>
    private static WorkflowExecutionRecord MapToDomain(WorkflowExecutionEntity entity)
    {
        return WorkflowExecutionRecord.Rehydrate(
            new WorkflowExecutionId(entity.Id),
            new WorkflowId(entity.WorkflowDefinitionId),
            new WorkflowRevisionId(entity.WorkflowRevisionId),
            entity.RevisionNumber,
            (WorkflowExecutionStatus)entity.Status,
            entity.CreatedAtUtc,
            entity.StartedAtUtc,
            entity.CompletedAtUtc,
            entity.FailureMessage,
            entity.RuntimeInstanceId,
            DeserializeOutputs(entity.OutputsJson));
    }

    /// <summary>
    /// Serializes safe execution outputs to JSON, or <see langword="null"/> when empty.
    /// </summary>
    /// <param name="outputs">The domain outputs dictionary.</param>
    /// <returns>The serialized JSON string or <see langword="null"/>.</returns>
    private static string? SerializeOutputs(IReadOnlyDictionary<string, string> outputs)
    {
        return outputs.Count == 0 ? null : JsonSerializer.Serialize(outputs);
    }

    /// <summary>
    /// Deserializes stored JSON execution outputs into a dictionary.
    /// </summary>
    /// <param name="json">The stored JSON string.</param>
    /// <returns>The deserialized outputs dictionary, or <see langword="null"/> when absent.</returns>
    private static IReadOnlyDictionary<string, string>? DeserializeOutputs(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
    }
}
