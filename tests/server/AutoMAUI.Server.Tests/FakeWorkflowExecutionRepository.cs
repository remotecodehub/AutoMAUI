using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// In-memory fake implementation of <see cref="IWorkflowExecutionRepository"/> for unit tests.
/// </summary>
internal sealed class FakeWorkflowExecutionRepository : IWorkflowExecutionRepository
{
    /// <summary>
    /// Stored execution records keyed by execution identifier.
    /// </summary>
    private readonly Dictionary<WorkflowExecutionId, WorkflowExecutionRecord> _executions = [];

    /// <summary>
    /// Retrieves an execution record by identifier.
    /// </summary>
    /// <param name="id">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching execution record or <see langword="null"/>.</returns>
    public Task<WorkflowExecutionRecord?> GetByIdAsync(
        WorkflowExecutionId id,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_executions.GetValueOrDefault(id));
    }

    /// <summary>
    /// Lists all execution records associated with a workflow definition, ordered newest first.
    /// </summary>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A read-only list of execution records.</returns>
    public Task<IReadOnlyList<WorkflowExecutionRecord>> ListByWorkflowIdAsync(
        WorkflowId workflowId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<WorkflowExecutionRecord> results = _executions.Values
            .Where(item => item.WorkflowId == workflowId)
            .OrderByDescending(static item => item.CreatedAtUtc)
            .ToArray();
        return Task.FromResult(results);
    }

    /// <summary>
    /// Adds a newly created execution record.
    /// </summary>
    /// <param name="execution">The execution record to store.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A completed task.</returns>
    public Task AddAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _executions[execution.Id] = execution;
        return Task.CompletedTask;
    }

    /// <summary>
    /// Updates an existing execution record in memory.
    /// </summary>
    /// <param name="execution">The updated execution record.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A completed task.</returns>
    public Task UpdateAsync(WorkflowExecutionRecord execution, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _executions[execution.Id] = execution;
        return Task.CompletedTask;
    }
}
