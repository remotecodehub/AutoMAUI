namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents a single declarative workflow step exchanged with AutoMAUI Server.
/// </summary>
public sealed record WorkflowStepDto
{
    /// <summary>
    /// Gets the step identifier unique within the workflow revision.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Gets the declarative activity type identifier.
    /// </summary>
    public string ActivityType { get; init; } = string.Empty;

    /// <summary>
    /// Gets the human-readable step name.
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Gets the optional declarative key/value parameters for the step.
    /// </summary>
    public Dictionary<string, string>? Parameters { get; init; }
}
