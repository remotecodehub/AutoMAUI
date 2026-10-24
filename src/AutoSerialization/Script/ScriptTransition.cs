namespace AutoSerialization;

/// <summary>
/// Explicit edge/transition connecting two nodes in an automation script.
/// </summary>
public sealed record ScriptTransition
{
    /// <summary>
    /// Source node identifier.
    /// </summary>
    public string FromNodeId { get; init; } = string.Empty;

    /// <summary>
    /// Target destination node identifier.
    /// </summary>
    public string ToNodeId { get; init; } = string.Empty;

    /// <summary>
    /// Logical port name (e.g. "next", "then", "else", "body", "completed", or an output port).
    /// </summary>
    public string? Port { get; init; }

    /// <summary>
    /// Optional transition condition expression.
    /// </summary>
    public string? Condition { get; init; }

    /// <summary>
    /// Initializes an empty transition.
    /// </summary>
    public ScriptTransition() { }

    /// <summary>
    /// Initializes a transition between two nodes.
    /// </summary>
    public ScriptTransition(string fromNodeId, string toNodeId, string? port = null, string? condition = null)
    {
        FromNodeId = fromNodeId;
        ToNodeId = toNodeId;
        Port = port;
        Condition = condition;
    }
}

