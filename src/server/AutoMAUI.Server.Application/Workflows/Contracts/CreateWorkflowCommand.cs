namespace AutoMAUI.Server.Application.Workflows.Contracts;

/// <summary>
/// Command for creating a new workflow definition with revision 1.
/// </summary>
/// <param name="Name">The unique workflow name.</param>
/// <param name="Description">An optional workflow description.</param>
/// <param name="Steps">The declarative steps for the initial revision.</param>
public sealed record CreateWorkflowCommand(
    string Name,
    string? Description,
    IReadOnlyList<WorkflowStepInput> Steps);
