namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>PUT /api/workflows/{id}</c>.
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
