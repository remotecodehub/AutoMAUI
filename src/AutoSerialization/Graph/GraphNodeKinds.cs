namespace AutoSerialization;

/// <summary>
/// Known standard node kinds supported in the canonical automation graph document.
/// Node kinds are stable string identifiers; the set is open for future extensibility via service packages and
/// capabilities, but the standard built-in kinds are validated deterministically without loading assemblies.
/// </summary>
public static class GraphNodeKinds
{
    // -----------------------------------------------------------------
    // Group: method / action
    // -----------------------------------------------------------------

    /// <summary>Action node that invokes an AutoSharp service capability method.</summary>
    public const string Action = "action";

    // -----------------------------------------------------------------
    // Group: property
    // -----------------------------------------------------------------

    /// <summary>Property node that reads or exposes a property value from a service or automation domain object.</summary>
    public const string Property = "property";

    // -----------------------------------------------------------------
    // Group: variable
    // -----------------------------------------------------------------

    /// <summary>Variable read node that reads the current value of a declared automation variable.</summary>
    public const string VariableRead = "variableRead";

    /// <summary>Variable write node that assigns a value to a declared automation variable.</summary>
    public const string VariableWrite = "variableWrite";

    // -----------------------------------------------------------------
    // Group: control-flow
    // -----------------------------------------------------------------

    /// <summary>
    /// Sequence node that groups child steps into an ordered sequence with a single entry and single exit.
    /// </summary>
    public const string Sequence = "sequence";

    /// <summary>
    /// Condition node implementing binary or multi-branch conditional flow (if/then/else or match).
    /// </summary>
    public const string Condition = "condition";

    /// <summary>
    /// Loop node implementing iterative control flow (forEach, while, or repeat-until).
    /// Back-edges to the loop body are explicitly represented by graph edges and do not constitute
    /// a prohibited structural cycle; they are only valid when the source node is the loop kind.
    /// </summary>
    public const string Loop = "loop";

    /// <summary>Return node marking the successful terminal exit of a graph or sub-graph scope.</summary>
    public const string Return = "return";

    /// <summary>Terminate node marking an explicit failure or abrupt termination terminal.</summary>
    public const string Terminate = "terminate";

    // -----------------------------------------------------------------
    // Lookup helpers
    // -----------------------------------------------------------------

    /// <summary>
    /// Set of all standard built-in graph node kinds recognized by the canonical graph validator.
    /// Unrecognized kinds produce a diagnostic but do not prevent round-trip serialization.
    /// </summary>
    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Action,
        Property,
        VariableRead,
        VariableWrite,
        Sequence,
        Condition,
        Loop,
        Return,
        Terminate,
    };

    /// <summary>
    /// Node kinds that belong to the control-flow group.
    /// </summary>
    public static readonly HashSet<string> ControlFlow = new(StringComparer.OrdinalIgnoreCase)
    {
        Sequence,
        Condition,
        Loop,
        Return,
        Terminate,
    };

    /// <summary>
    /// Node kinds that belong to the method/action group.
    /// </summary>
    public static readonly HashSet<string> Method = new(StringComparer.OrdinalIgnoreCase)
    {
        Action,
    };

    /// <summary>
    /// Node kinds that belong to the property group.
    /// </summary>
    public static readonly HashSet<string> PropertyGroup = new(StringComparer.OrdinalIgnoreCase)
    {
        Property,
    };

    /// <summary>
    /// Node kinds that belong to the variable group.
    /// </summary>
    public static readonly HashSet<string> Variable = new(StringComparer.OrdinalIgnoreCase)
    {
        VariableRead,
        VariableWrite,
    };

    /// <summary>
    /// Loop kinds that represent supported loop variants for <see cref="Loop"/> nodes.
    /// </summary>
    public static readonly HashSet<string> LoopKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "forEach",
        "while",
        "repeat",
    };
}

