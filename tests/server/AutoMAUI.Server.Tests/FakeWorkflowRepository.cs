using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// In-memory fake implementation of <see cref="IWorkflowRepository"/> for fast unit tests.
/// </summary>
internal sealed class FakeWorkflowRepository : IWorkflowRepository
{
    /// <summary>
    /// In-memory store keyed by workflow identifier.
    /// </summary>
    private readonly Dictionary<WorkflowId, WorkflowDefinition> _workflows = [];

    /// <summary>
    /// Retrieves a workflow definition by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The matching workflow definition or <see langword="null"/>.</returns>
    public Task<WorkflowDefinition?> GetByIdAsync(WorkflowId id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_workflows.GetValueOrDefault(id));
    }

    /// <summary>
    /// Lists all stored workflow definitions ordered by most recently updated first.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A read-only list of workflow definitions.</returns>
    public Task<IReadOnlyList<WorkflowDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<WorkflowDefinition> result = _workflows.Values
            .OrderByDescending(static workflow => workflow.UpdatedAtUtc)
            .ToArray();
        return Task.FromResult(result);
    }

    /// <summary>
    /// Retrieves the revision history for a workflow ordered ascending by revision number.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The ordered revisions, or <see langword="null"/> when the workflow does not exist.</returns>
    public Task<IReadOnlyList<WorkflowRevision>?> GetRevisionsAsync(
        WorkflowId id,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_workflows.TryGetValue(id, out var workflow))
        {
            return Task.FromResult<IReadOnlyList<WorkflowRevision>?>(null);
        }

        IReadOnlyList<WorkflowRevision> revisions = workflow.Revisions
            .OrderBy(static revision => revision.RevisionNumber)
            .ToArray();
        return Task.FromResult<IReadOnlyList<WorkflowRevision>?>(revisions);
    }

    /// <summary>
    /// Checks whether a workflow with the same normalized name exists.
    /// </summary>
    /// <param name="name">The workflow name to check.</param>
    /// <param name="excludeId">An optional workflow identifier to exclude.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns><see langword="true"/> if a conflicting name exists; otherwise <see langword="false"/>.</returns>
    public Task<bool> ExistsByNameAsync(
        string name,
        WorkflowId? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = WorkflowDomainValidator.NormalizeName(name);
        var exists = _workflows.Values.Any(workflow =>
            (!excludeId.HasValue || workflow.Id != excludeId.Value) &&
            WorkflowDomainValidator.NormalizeName(workflow.Name) == normalized);

        return Task.FromResult(exists);
    }

    /// <summary>
    /// Adds a newly created workflow definition to the in-memory store.
    /// </summary>
    /// <param name="workflow">The workflow definition to add.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A completed task.</returns>
    public Task AddAsync(WorkflowDefinition workflow, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = WorkflowDomainValidator.NormalizeName(workflow.Name);
        if (_workflows.Values.Any(existing => WorkflowDomainValidator.NormalizeName(existing.Name) == normalized))
        {
            throw new WorkflowConflictException($"A workflow named '{workflow.Name}' already exists.");
        }

        _workflows[workflow.Id] = workflow;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Persists an updated workflow and its newly appended revision in memory.
    /// </summary>
    /// <param name="workflow">The updated workflow definition.</param>
    /// <param name="newRevision">The newly created revision.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A completed task.</returns>
    public Task AddRevisionAsync(
        WorkflowDefinition workflow,
        WorkflowRevision newRevision,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = WorkflowDomainValidator.NormalizeName(workflow.Name);
        if (_workflows.Values.Any(existing =>
            existing.Id != workflow.Id &&
            WorkflowDomainValidator.NormalizeName(existing.Name) == normalized))
        {
            throw new WorkflowConflictException($"A workflow named '{workflow.Name}' already exists.");
        }

        _workflows[workflow.Id] = workflow;
        return Task.CompletedTask;
    }
}
