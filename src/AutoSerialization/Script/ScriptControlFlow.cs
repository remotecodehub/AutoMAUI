namespace AutoSerialization;

/// <summary>
/// Defines control-flow structures (branching, conditions, and loops) for an automation node.
/// </summary>
public sealed record ScriptControlFlow
{
    /// <summary>
    /// Boolean condition expression or variable name to evaluate.
    /// </summary>
    public string? Condition { get; init; }

    /// <summary>
    /// Target node identifier when the condition evaluates to true.
    /// </summary>
    public string? ThenNodeId { get; init; }

    /// <summary>
    /// Target node identifier when the condition evaluates to false.
    /// </summary>
    public string? ElseNodeId { get; init; }

    /// <summary>
    /// Multi-case branch targets for switch/match conditional patterns.
    /// </summary>
    public IReadOnlyList<ScriptBranch>? Branches { get; init; }

    /// <summary>
    /// Kind of loop (e.g. "forEach", "while", "repeat").
    /// </summary>
    public string? LoopKind { get; init; }

    /// <summary>
    /// Collection expression or variable name to iterate over for a forEach loop.
    /// </summary>
    public string? Collection { get; init; }

    /// <summary>
    /// Variable name receiving the current item in a forEach loop.
    /// </summary>
    public string? ItemVariable { get; init; }

    /// <summary>
    /// Variable name receiving the current iteration index in a loop.
    /// </summary>
    public string? IndexVariable { get; init; }

    /// <summary>
    /// Target node identifier for the entry of the loop body.
    /// </summary>
    public string? BodyNodeId { get; init; }

    /// <summary>
    /// Target node identifier to transition to once the loop finishes all iterations.
    /// </summary>
    public string? CompletedNodeId { get; init; }
}

