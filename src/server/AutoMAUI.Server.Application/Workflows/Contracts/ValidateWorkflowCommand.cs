namespace AutoMAUI.Server.Application.Workflows.Contracts;

/// <summary>
/// Command for validating a candidate workflow definition without persisting it.
/// </summary>
/// <param name="Name">The candidate workflow name.</param>
/// <param name="Description">The optional candidate description.</param>
/// <param name="Steps">The candidate declarative steps.</param>
public sealed record ValidateWorkflowCommand(
    string Name,
    string? Description,
    IReadOnlyList<WorkflowStepInput> Steps);
