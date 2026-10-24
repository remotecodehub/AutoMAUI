namespace AutoSerialization;

/// <summary>
/// Known standard node kinds supported in automation scripts.
/// </summary>
public static class ScriptNodeKinds
{
    /// <summary>Action node that invokes an AutoSharp service action.</summary>
    public const string Action = "action";

    /// <summary>Conditional branching node (if/then/else or match).</summary>
    public const string Condition = "condition";

    /// <summary>Looping/iteration node (forEach, while, repeat).</summary>
    public const string Loop = "loop";

    /// <summary>Sequence node grouping child steps.</summary>
    public const string Sequence = "sequence";

    /// <summary>Variable assignment or modification node.</summary>
    public const string Variable = "variable";

    /// <summary>Return / exit node indicating script completion and producing script outputs.</summary>
    public const string Return = "return";

    /// <summary>Explicit termination / failure node.</summary>
    public const string Terminate = "terminate";

    /// <summary>
    /// Set of all standard built-in node kinds.
    /// </summary>
    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Action,
        Condition,
        Loop,
        Sequence,
        Variable,
        Return,
        Terminate
    };
}

