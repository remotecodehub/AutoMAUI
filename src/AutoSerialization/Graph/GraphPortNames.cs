namespace AutoSerialization;

/// <summary>
/// Well-known semantic port identifiers used in graph edges to distinguish multiple outgoing or
/// incoming connections on a single node.
/// </summary>
/// <remarks>
/// Ports are domain concepts derived from the execution semantics of each node kind.
/// They are NOT visual Cytoscape port anchors or DOM attachment points.
/// A port identifier must have a clear execution-semantic meaning.
/// </remarks>
public static class GraphPortNames
{
    // Generic data flow

    /// <summary>Default input port for a node that has a single value input.</summary>
    public const string Input = "input";

    /// <summary>Default output port for a node that produces a single value output.</summary>
    public const string Output = "output";

    // Sequential control flow

    /// <summary>Default sequential successor port (execution continues to the next node).</summary>
    public const string Next = "next";

    // Conditional branching (condition nodes)

    /// <summary>Port taken when the condition evaluates to true.</summary>
    public const string Then = "then";

    /// <summary>Port taken when the condition evaluates to false.</summary>
    public const string Else = "else";

    // Loop (loop nodes)

    /// <summary>Port connecting the loop to its body (first node of each iteration).</summary>
    public const string Body = "body";

    /// <summary>Port taken after all loop iterations have completed.</summary>
    public const string Completed = "completed";

    // Return / terminal

    /// <summary>Return value port for nodes that produce a terminal output.</summary>
    public const string Value = "value";

    /// <summary>
    /// Set of all standard built-in port names recognized by the graph validator for semantic checking.
    /// </summary>
    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Input,
        Output,
        Next,
        Then,
        Else,
        Body,
        Completed,
        Value,
    };
}

