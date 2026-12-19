namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/workflows</c>.
/// </summary>
public sealed record CreateWorkflowRequest
{
    /// <summary>
    /// Gets the unique workflow name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets an optional workflow description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the declarative steps comprising the initial revision.
    /// </summary>
    public IReadOnlyList<WorkflowStepDto> Steps { get; init; } = [];
}
