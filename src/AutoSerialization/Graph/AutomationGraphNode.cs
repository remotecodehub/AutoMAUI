using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Represents a single discrete node in the canonical automation graph document.
/// A node is the fundamental unit of automation behavior: it can represent a property read,
/// a variable operation, a service method invocation, or a control-flow construct.
/// </summary>
/// <remarks>
/// <para>
/// Node identity is stable and independent of:
/// <list type="bullet">
///   <item>visual position (X/Y coordinates);</item>
///   <item>index in the nodes collection;</item>
///   <item>Cytoscape element ID or DOM ID;</item>
///   <item>Blazor component identity;</item>
///   <item>any other UI detail.</item>
/// </list>
/// </para>
/// <para>
/// The node model preserves the structural metadata and stable references required for
/// type checking (Issue #10), expression evaluation (Issue #11), and runtime execution (Issue #13)
/// without implementing those behaviors itself.
/// </para>
/// </remarks>
public sealed record AutomationGraphNode
{
    // -----------------------------------------------------------------
    // Identity
    // -----------------------------------------------------------------

    /// <summary>
    /// Stable, unique identifier for this node within the graph document.
    /// Valid pattern: <c>^[A-Za-z_][A-Za-z0-9_.-]*$</c>.
    /// Must be unique within the graph (case-insensitively) to prevent collisions on
    /// case-insensitive file systems and in diagnostics.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Optional human-readable display name or title for this node.</summary>
    public string? Name { get; init; }

    /// <summary>Optional human-readable description of what this node does.</summary>
    public string? Description { get; init; }

    // -----------------------------------------------------------------
    // Kind
    // -----------------------------------------------------------------

    /// <summary>
    /// Node kind identifier (e.g. "action", "property", "variableRead", "condition", "loop").
    /// See <see cref="GraphNodeKinds"/> for the set of standard built-in kinds.
    /// </summary>
    public string Kind { get; init; } = GraphNodeKinds.Action;

    // -----------------------------------------------------------------
    // Kind-specific data — service/action nodes
    // -----------------------------------------------------------------

    /// <summary>
    /// Service and action reference for nodes of kind <see cref="GraphNodeKinds.Action"/>.
    /// Required when <see cref="Kind"/> is <c>action</c>.
    /// </summary>
    public GraphServiceReference? Service { get; init; }

    // -----------------------------------------------------------------
    // Kind-specific data — property nodes
    // -----------------------------------------------------------------

    /// <summary>
    /// Property reference for nodes of kind <see cref="GraphNodeKinds.Property"/>.
    /// Required when <see cref="Kind"/> is <c>property</c>.
    /// </summary>
    public GraphPropertyReference? Property { get; init; }

    // -----------------------------------------------------------------
    // Kind-specific data — variable nodes
    // -----------------------------------------------------------------

    /// <summary>
    /// Variable reference for nodes of kind <see cref="GraphNodeKinds.VariableRead"/>
    /// or <see cref="GraphNodeKinds.VariableWrite"/>.
    /// Required when <see cref="Kind"/> is <c>variableRead</c> or <c>variableWrite</c>.
    /// </summary>
    public GraphVariableReference? Variable { get; init; }

    // -----------------------------------------------------------------
    // Kind-specific data — control-flow nodes
    // -----------------------------------------------------------------

    /// <summary>
    /// Control-flow configuration for condition, loop, and sequence nodes.
    /// Required when <see cref="Kind"/> is one of the control-flow kinds.
    /// </summary>
    public GraphControlFlow? ControlFlow { get; init; }

    // -----------------------------------------------------------------
    // Type system metadata (Issue #10)
    // -----------------------------------------------------------------

    /// <summary>
    /// Optional declarative input port type descriptors keyed by input port name (Issue #10).
    /// Enables static value-flow validation on nodes independent of runtime execution.
    /// </summary>
    public IReadOnlyDictionary<string, AutomationTypeDescriptor>? Inputs { get; init; }

    /// <summary>
    /// Optional declarative output port type descriptors keyed by output port name (Issue #10).
    /// Enables static value-flow validation on nodes independent of runtime execution.
    /// </summary>
    public IReadOnlyDictionary<string, AutomationTypeDescriptor>? Outputs { get; init; }

    /// <summary>
    /// Optional primary output type descriptor produced by this node (Issue #10).
    /// Used when the node produces a single output value without requiring named output port maps.
    /// </summary>
    public AutomationTypeDescriptor? OutputType { get; init; }

    // -----------------------------------------------------------------
    // Metadata — extensibility
    // -----------------------------------------------------------------

    /// <summary>
    /// Additional extensible metadata properties preserved during round-trip serialization.
    /// These are not interpreted by the graph model or validator.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalData { get; init; }
}

