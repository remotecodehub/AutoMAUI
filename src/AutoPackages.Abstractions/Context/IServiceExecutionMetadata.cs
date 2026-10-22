namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Provides execution metadata for the currently running automation node and step.
/// </summary>
public interface IServiceExecutionMetadata
{
    /// <summary>
    /// Gets the unique execution run identifier.
    /// </summary>
    string ExecutionId { get; }

    /// <summary>
    /// Gets the identifier of the node currently executing in the graph.
    /// </summary>
    string NodeId { get; }

    /// <summary>
    /// Gets the identifier of the automation being executed.
    /// </summary>
    string AutomationId { get; }

    /// <summary>
    /// Gets contextual runtime properties and environment tags.
    /// </summary>
    IReadOnlyDictionary<string, string> Properties { get; }
}

