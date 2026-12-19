using System.Collections.ObjectModel;

namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents a single immutable declarative step within a workflow revision.
/// </summary>
public sealed class WorkflowStep
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowStep"/> class.
    /// </summary>
    /// <param name="id">The step identifier unique within its workflow revision.</param>
    /// <param name="activityType">The declarative activity identifier for the step.</param>
    /// <param name="name">The human-readable step name.</param>
    /// <param name="parameters">Optional declarative string parameters for the step.</param>
    public WorkflowStep(
        string id,
        string activityType,
        string name,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        Id = (id ?? string.Empty).Trim();
        ActivityType = (activityType ?? string.Empty).Trim();
        Name = (name ?? string.Empty).Trim();

        var copy = parameters is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(parameters, StringComparer.Ordinal);

        Parameters = new ReadOnlyDictionary<string, string>(copy);
    }

    /// <summary>
    /// Gets the step identifier unique within the workflow revision.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the declarative activity type identifier.
    /// </summary>
    public string ActivityType { get; }

    /// <summary>
    /// Gets the human-readable name of the step.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the immutable declarative parameters for the step.
    /// </summary>
    public IReadOnlyDictionary<string, string> Parameters { get; }
}
