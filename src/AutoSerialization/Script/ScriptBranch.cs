namespace AutoSerialization;

/// <summary>
/// Represents a branch target for multi-case conditional branching.
/// </summary>
public sealed record ScriptBranch
{
    /// <summary>
    /// Case value or expression string (e.g. "approved", "rejected", "default").
    /// </summary>
    public string Case { get; init; } = string.Empty;

    /// <summary>
    /// Node identifier to transition to when this case matches.
    /// </summary>
    public string TargetNodeId { get; init; } = string.Empty;

    /// <summary>
    /// Optional description for this branch.
    /// </summary>
    public string? Description { get; init; }
}

