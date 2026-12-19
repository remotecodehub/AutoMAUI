using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP request payload for updating a workflow definition by creating a new immutable revision.
/// </summary>
public sealed record UpdateWorkflowRequest
{
    /// <summary>
    /// Gets the updated workflow name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets an optional updated workflow description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets an optional updated lifecycle status.
    /// </summary>
    public WorkflowStatus? Status { get; init; }

    /// <summary>
    /// Gets the declarative steps comprising the new revision.
    /// </summary>
    public IReadOnlyList<WorkflowStepDto> Steps { get; init; } = [];

    /// <summary>
    /// Gets an optional expected current revision number for optimistic concurrency checks.
    /// </summary>
    public int? ExpectedRevisionNumber { get; init; }
}
