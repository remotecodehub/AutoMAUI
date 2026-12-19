using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Command representing an explicit caller approval to convert a validated workflow proposal into a persisted workflow definition or revision.
/// </summary>
/// <param name="Approved">Must be explicitly <see langword="true"/> to authorize persisting the proposal.</param>
/// <param name="Name">The approved workflow name.</param>
/// <param name="Description">The approved workflow description.</param>
/// <param name="Steps">The approved canonical workflow steps.</param>
/// <param name="TargetWorkflowId">Optional existing workflow identifier to update as a new immutable revision instead of creating a new workflow.</param>
/// <param name="ExpectedRevisionNumber">Optional optimistic concurrency revision number when updating an existing workflow.</param>
/// <param name="TargetStatus">Optional workflow status when updating an existing workflow.</param>
public sealed record ApproveWorkflowProposalCommand(
    bool Approved,
    string Name,
    string? Description,
    IReadOnlyList<WorkflowStepInput> Steps,
    Guid? TargetWorkflowId = null,
    int? ExpectedRevisionNumber = null,
    WorkflowStatus? TargetStatus = null);
