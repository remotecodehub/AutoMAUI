namespace AutoSerialization;

/// <summary>
/// Declarative control-flow configuration for graph nodes that alter execution paths.
/// Used by <see cref="GraphNodeKinds.Condition"/>, <see cref="GraphNodeKinds.Loop"/>,
/// and <see cref="GraphNodeKinds.Sequence"/> nodes.
/// </summary>
/// <remarks>
/// All fields are purely declarative structural identifiers. The graph validator checks structural
/// consistency (e.g. required fields present, referenced node IDs exist) but does not evaluate
/// conditions, execute loops, or perform scheduling. Those behaviors belong to Issues #11 and #13.
/// </remarks>
public sealed record GraphControlFlow
{
    // -----------------------------------------------------------------
    // Condition (if/then/else / multi-branch match)
    // -----------------------------------------------------------------

    /// <summary>
    /// Condition expression placeholder (e.g. "ExtractedTotal &lt; 5000.0").
    /// The expression syntax is preserved verbatim; evaluation belongs to Issue #11.
    /// </summary>
    public string? Condition { get; init; }

    /// <summary>Target node ID when the condition evaluates to true.</summary>
    public string? ThenNodeId { get; init; }

    /// <summary>Target node ID when the condition evaluates to false.</summary>
    public string? ElseNodeId { get; init; }

    /// <summary>
    /// Multi-branch targets for match/switch control flow.
    /// Each branch maps a case label to a target node.
    /// </summary>
    public IReadOnlyList<GraphBranch>? Branches { get; init; }

    // -----------------------------------------------------------------
    // Loop (forEach / while / repeat)
    // -----------------------------------------------------------------

    /// <summary>
    /// Loop variant. Recognized values: "forEach", "while", "repeat".
    /// </summary>
    public string? LoopKind { get; init; }

    /// <summary>
    /// Collection expression or variable name to iterate over (for forEach loops).
    /// Preserved as a raw string; expression evaluation belongs to Issue #11.
    /// </summary>
    public string? Collection { get; init; }

    /// <summary>Variable name that holds the current iteration item (for forEach loops).</summary>
    public string? ItemVariable { get; init; }

    /// <summary>Variable name that holds the current iteration index (for forEach loops).</summary>
    public string? IndexVariable { get; init; }

    /// <summary>
    /// Node ID of the loop body — the first node executed on each iteration.
    /// Back-edges from the body back to the loop node represent a structurally valid cycle when the
    /// parent node is a <see cref="GraphNodeKinds.Loop"/> node.
    /// </summary>
    public string? BodyNodeId { get; init; }

    /// <summary>
    /// Node ID to execute after the loop completes all iterations.
    /// </summary>
    public string? CompletedNodeId { get; init; }
}

