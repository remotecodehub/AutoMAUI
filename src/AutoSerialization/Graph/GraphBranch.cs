namespace AutoSerialization;

/// <summary>
/// A single branch target within a multi-branch control-flow condition (match/switch).
/// </summary>
public sealed record GraphBranch
{
    /// <summary>
    /// The case label or match value for this branch (e.g. "approved", "rejected", "default").
    /// </summary>
    public string Case { get; init; } = string.Empty;

    /// <summary>Target node ID to transfer control to when this branch is taken.</summary>
    public string TargetNodeId { get; init; } = string.Empty;

    /// <summary>Optional human-readable description of this branch.</summary>
    public string? Description { get; init; }
}

