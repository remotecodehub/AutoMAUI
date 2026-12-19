namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP request payload for <c>POST /api/workflows/validate</c>.
/// </summary>
public sealed record ValidateWorkflowRequest
{
    /// <summary>
    /// Gets the candidate workflow name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets an optional candidate workflow description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the candidate declarative steps to validate.
    /// </summary>
    public IReadOnlyList<WorkflowStepDto> Steps { get; init; } = [];
}
