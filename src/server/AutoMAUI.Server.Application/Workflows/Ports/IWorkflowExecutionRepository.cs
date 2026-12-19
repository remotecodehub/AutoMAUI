using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Ports;

/// <summary>
/// Application-owned persistence port for storing and retrieving workflow execution records.
/// </summary>
public interface IWorkflowExecutionRepository
{
    /// <summary>
    /// Retrieves an execution record by its identifier.
    /// </summary>
    /// <param name="id">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching <see cref="WorkflowExecutionRecord"/>, or <see langword="null"/> if not found.</returns>
    Task<WorkflowExecutionRecord?> GetByIdAsync(
        WorkflowExecutionId id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all execution records associated with a workflow definition, ordered newest first.
    /// </summary>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of execution records.</returns>
    Task<IReadOnlyList<WorkflowExecutionRecord>> ListByWorkflowIdAsync(
        WorkflowId workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a newly created execution record.
    /// </summary>
    /// <param name="execution">The execution record to persist.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task AddAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists updated lifecycle state, correlation ID, timestamps, and failure diagnostics for an execution record.
    /// </summary>
    /// <param name="execution">The updated execution record.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task UpdateAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default);
}
