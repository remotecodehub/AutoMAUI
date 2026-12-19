using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Contracts;

/// <summary>
/// Command for updating a workflow definition by appending a new immutable revision.
/// </summary>
/// <param name="WorkflowId">The identifier of the workflow to update.</param>
/// <param name="Name">The updated workflow name.</param>
/// <param name="Description">The updated workflow description.</param>
/// <param name="Status">An optional updated lifecycle status.</param>
/// <param name="Steps">The declarative steps for the new revision.</param>
/// <param name="ExpectedRevisionNumber">Optional expected current revision number for optimistic concurrency.</param>
public sealed record UpdateWorkflowCommand(
    Guid WorkflowId,
    string Name,
    string? Description,
    WorkflowStatus? Status,
    IReadOnlyList<WorkflowStepInput> Steps,
    int? ExpectedRevisionNumber = null);
