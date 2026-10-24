namespace AutoSerialization;

/// <summary>
/// Represents a directed edge (connection) between two nodes in the canonical automation graph.
/// An edge connects a source port on one node to a target port on another node.
/// </summary>
/// <remarks>
/// <para>
/// Edges are domain-level directed connections, not Cytoscape visual elements.
/// Port names carry execution semantics (e.g. "then", "else", "body") rather than visual anchor positions.
/// </para>
/// <para>
/// Edge identity is derived from the combination of (sourceNodeId, sourcePort, targetNodeId, targetPort).
/// Two edges with identical (source, sourcePort, target, targetPort) are considered duplicates.
/// </para>
/// </remarks>
public sealed record GraphEdge
{
    // -----------------------------------------------------------------
    // Source endpoint
    // -----------------------------------------------------------------

    /// <summary>
    /// Identifier of the source (origin) node. Must reference an existing node in the graph.
    /// </summary>
    public string SourceNodeId { get; init; } = string.Empty;

    /// <summary>
    /// Logical port name on the source node from which this edge originates
    /// (e.g. "output", "then", "else", "body", "completed").
    /// May be null for simple sequential edges where no port discrimination is needed.
    /// </summary>
    public string? SourcePort { get; init; }

    // -----------------------------------------------------------------
    // Target endpoint
    // -----------------------------------------------------------------

    /// <summary>
    /// Identifier of the target (destination) node. Must reference an existing node in the graph.
    /// </summary>
    public string TargetNodeId { get; init; } = string.Empty;

    /// <summary>
    /// Logical port name on the target node into which this edge connects
    /// (e.g. "input", "value").
    /// May be null for simple sequential edges.
    /// </summary>
    public string? TargetPort { get; init; }

    /// <summary>
    /// Optional human-readable label for this edge.
    /// </summary>
    public string? Label { get; init; }

    /// <summary>Initializes an empty edge.</summary>
    public GraphEdge() { }

    /// <summary>Initializes a directed edge between two nodes with optional port qualifiers.</summary>
    public GraphEdge(
        string sourceNodeId,
        string targetNodeId,
        string? sourcePort = null,
        string? targetPort = null,
        string? label = null)
    {
        SourceNodeId = sourceNodeId;
        TargetNodeId = targetNodeId;
        SourcePort = sourcePort;
        TargetPort = targetPort;
        Label = label;
    }
}

