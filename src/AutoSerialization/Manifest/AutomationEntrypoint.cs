namespace AutoSerialization;

/// <summary>
/// Represents an entrypoint reference for an automation package (such as a graph or a script).
/// </summary>
public sealed record AutomationEntrypoint
{
    /// <summary>
    /// The kind of entrypoint, such as "graph" or "script".
    /// </summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>
    /// Package-relative path to the entrypoint document (e.g. "automation/graph.json").
    /// </summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Optional identifier for this entrypoint.
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// Optional human-readable description of this entrypoint.
    /// </summary>
    public string? Description { get; init; }
}

