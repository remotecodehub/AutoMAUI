using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Ports;

/// <summary>
/// Application-owned persistence port for storing and retrieving workflow definitions and immutable revisions.
/// </summary>
public interface IWorkflowRepository
{
    /// <summary>
    /// Retrieves a workflow definition and its revision history by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching <see cref="WorkflowDefinition"/>, or <see langword="null"/> if not found.</returns>
    Task<WorkflowDefinition?> GetByIdAsync(WorkflowId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all persisted workflow definitions ordered by most recently updated first.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of workflow definitions.</returns>
    Task<IReadOnlyList<WorkflowDefinition>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves all immutable revisions for a workflow ordered ascending by revision number.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of revisions, or <see langword="null"/> if the workflow does not exist.</returns>
    Task<IReadOnlyList<WorkflowRevision>?> GetRevisionsAsync(WorkflowId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether another workflow already uses the specified name (case-insensitive).
    /// </summary>
    /// <param name="name">The workflow name to check.</param>
    /// <param name="excludeId">An optional workflow identifier to exclude from the check.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns><see langword="true"/> if a conflicting workflow name exists; otherwise <see langword="false"/>.</returns>
    Task<bool> ExistsByNameAsync(
        string name,
        WorkflowId? excludeId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a newly created workflow definition and its initial revision.
    /// </summary>
    /// <param name="workflow">The workflow definition to persist.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task AddAsync(WorkflowDefinition workflow, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a workflow metadata update together with a newly appended immutable revision.
    /// </summary>
    /// <param name="workflow">The updated workflow aggregate.</param>
    /// <param name="newRevision">The newly created revision to append.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task AddRevisionAsync(
        WorkflowDefinition workflow,
        WorkflowRevision newRevision,
        CancellationToken cancellationToken = default);
}
