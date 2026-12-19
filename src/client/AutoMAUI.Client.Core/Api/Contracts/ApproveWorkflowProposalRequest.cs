namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/v1/workflows/proposals/approve</c>.
/// </summary>
public sealed record ApproveWorkflowProposalRequest
{
    /// <summary>
    /// Gets a value indicating explicit user approval before persistence.
    /// </summary>
    public bool Approved { get; init; }

    /// <summary>
    /// Gets the workflow name to persist.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets the optional workflow description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the declarative steps to persist.
    /// </summary>
    public IReadOnlyList<WorkflowStepDto> Steps { get; init; } = [];

    /// <summary>
    /// Gets an optional existing workflow identifier when saving as a new revision.
    /// </summary>
    public Guid? TargetWorkflowId { get; init; }

    /// <summary>
    /// Gets an optional expected current revision number for optimistic concurrency.
    /// </summary>
    public int? ExpectedRevisionNumber { get; init; }

    /// <summary>
    /// Gets an optional target lifecycle status.
    /// </summary>
    public WorkflowStatus? TargetStatus { get; init; }
}
