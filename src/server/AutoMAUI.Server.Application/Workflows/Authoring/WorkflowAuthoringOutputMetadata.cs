namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Describes a single declared output produced by an authoring catalog action.
/// </summary>
/// <param name="Name">The output name.</param>
/// <param name="Type">The declared output data type.</param>
/// <param name="Description">Human-readable description of the output.</param>
/// <param name="Nullable">Whether the output may be null.</param>
public sealed record WorkflowAuthoringOutputMetadata(
    string Name,
    string Type,
    string Description,
    bool Nullable);
