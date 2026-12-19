using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP request payload explicitly approving a validated workflow proposal for persistence.
/// </summary>
public sealed class ApproveWorkflowProposalRequest
{
    /// <summary>
    /// Gets or sets a value indicating explicit caller approval. Must be <see langword="true"/> to persist.
    /// </summary>
    public bool Approved { get; set; }

    /// <summary>
    /// Gets or sets the approved workflow name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the approved workflow description.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the approved canonical workflow steps.
    /// </summary>
    public IReadOnlyList<WorkflowStepDto> Steps { get; set; } = [];

    /// <summary>
    /// Gets or sets an optional existing workflow identifier to update as a new immutable revision.
    /// </summary>
    public Guid? TargetWorkflowId { get; set; }

    /// <summary>
    /// Gets or sets an optional expected revision number for optimistic concurrency when updating an existing workflow.
    /// </summary>
    public int? ExpectedRevisionNumber { get; set; }

    /// <summary>
    /// Gets or sets an optional target workflow status when updating an existing workflow.
    /// </summary>
    public WorkflowStatus? TargetStatus { get; set; }
}
