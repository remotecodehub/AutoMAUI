using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Represents a single discrete unit or step within an automation script document.
/// Directly maps to a canonical graph node in the AutoMAUI execution platform.
/// </summary>
public sealed record AutomationScriptNode
{
    /// <summary>
    /// Unique and stable identifier for this node within the script document.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Optional human-readable display name or title for this node.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Optional human-readable description of what this node does.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// The node kind (e.g. "action", "condition", "loop", "sequence", "variable", "return").
    /// </summary>
    public string Kind { get; init; } = ScriptNodeKinds.Action;

    /// <summary>
    /// Optional explicit sequence ordering index for linear sequential scripts.
    /// </summary>
    public int? Order { get; init; }

    /// <summary>
    /// Identifier of the next node to execute in sequential control flow.
    /// </summary>
    public string? Next { get; init; }

    /// <summary>
    /// List of upstream node identifiers that must complete execution before this node can run (DAG execution dependencies).
    /// </summary>
    public IReadOnlyList<string>? DependsOn { get; init; }

    /// <summary>
    /// Service reference for action nodes invoking AutoSharp service packages.
    /// </summary>
    public ScriptServiceReference? Service { get; init; }

    /// <summary>
    /// Input parameters and property bindings passed to this node.
    /// </summary>
    public IReadOnlyDictionary<string, ScriptParameterValue>? Parameters { get; init; }

    /// <summary>
    /// Output ports produced by this node.
    /// </summary>
    public IReadOnlyList<ScriptOutputDeclaration>? Outputs { get; init; }

    /// <summary>
    /// Control-flow specifications (conditions, branching, loops) when this node alters execution paths.
    /// </summary>
    public ScriptControlFlow? ControlFlow { get; init; }

    /// <summary>
    /// Additional extensible metadata properties.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalData { get; init; }
}

