using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows;

/// <summary>
/// Defines application use cases for managing workflow definitions and immutable revisions.
/// </summary>
public interface IWorkflowService
{
    /// <summary>
    /// Validates and persists a new workflow definition with revision 1.
    /// </summary>
    /// <param name="command">The workflow creation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created workflow or failure details.</returns>
    Task<ApplicationResult<WorkflowDefinition>> CreateAsync(
        CreateWorkflowCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a workflow definition by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the workflow or not-found failure.</returns>
    Task<ApplicationResult<WorkflowDefinition>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all persisted workflow definitions.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A read-only list of workflow definitions.</returns>
    Task<IReadOnlyList<WorkflowDefinition>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a workflow definition by validating and appending a new immutable revision.
    /// </summary>
    /// <param name="command">The workflow update command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated workflow or failure details.</returns>
    Task<ApplicationResult<WorkflowDefinition>> UpdateAsync(
        UpdateWorkflowCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the immutable revision history for a workflow definition.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the ordered revisions or not-found failure.</returns>
    Task<ApplicationResult<IReadOnlyList<WorkflowRevision>>> GetRevisionsAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a candidate workflow definition without persisting any changes.
    /// </summary>
    /// <param name="command">The validation command.</param>
    /// <returns>The <see cref="WorkflowValidationResult"/> describing validity and any errors.</returns>
    WorkflowValidationResult Validate(ValidateWorkflowCommand command);
}
