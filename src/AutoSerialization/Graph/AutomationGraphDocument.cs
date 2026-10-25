using System.Text.Json.Serialization;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Root serialized document model for the canonical automation graph (stored at "automation/graph.json").
/// Represents the platform-independent, serializable description of an automation workflow as a
/// directed graph of typed nodes connected by semantic edges.
/// </summary>
/// <remarks>
/// <para>
/// The graph document is the canonical model of automation intent. It is:
/// <list type="bullet">
///   <item>independent of Cytoscape, MAUI, Blazor, MudBlazor, or any UI framework;</item>
///   <item>independent of any CI provider;</item>
///   <item>independent of NuGet service package assemblies;</item>
///   <item>safe for Git versioning, structured diffs, and headless processing;</item>
///   <item>deterministic and portable across platforms.</item>
/// </list>
/// </para>
/// <para>
/// Visual position, Cytoscape element IDs, DOM IDs, and rendering metadata must never appear
/// in this document. The runtime (Issue #13) and designer (AutoMAUI) consume this model as adapters.
/// </para>
/// </remarks>
public sealed record AutomationGraphDocument
{
    // -----------------------------------------------------------------
    // Schema annotation (optional)
    // -----------------------------------------------------------------

    /// <summary>Optional URL referencing the graph JSON schema for tooling support.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    // -----------------------------------------------------------------
    // Versioning
    // -----------------------------------------------------------------

    /// <summary>
    /// Package format version string (e.g. "0.1").
    /// Subordinate to the overall package format version policy (Issue #16).
    /// </summary>
    public string FormatVersion { get; init; } = PackageFormatVersion.Current;

    // -----------------------------------------------------------------
    // Identity
    // -----------------------------------------------------------------

    /// <summary>
    /// Stable, unique identifier for this graph document (e.g. "main", "invoice_workflow").
    /// Valid pattern: <c>^[A-Za-z_][A-Za-z0-9_.-]*$</c>.
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Optional human-readable display name.</summary>
    public string? Name { get; init; }

    /// <summary>Optional human-readable description of what this automation graph performs.</summary>
    public string? Description { get; init; }

    /// <summary>Optional semantic version of the graph definition.</summary>
    public string? Version { get; init; }

    // -----------------------------------------------------------------
    // Entrypoint
    // -----------------------------------------------------------------

    /// <summary>
    /// Identifier of the entrypoint or starting node in this graph.
    /// If null or omitted, defaults to the first node in the <see cref="Nodes"/> collection.
    /// </summary>
    public string? EntrypointNodeId { get; init; }

    /// <summary>
    /// Optional workflow-scoped automation variables declared within the scope of this graph document.
    /// </summary>
    [JsonConverter(typeof(AutomationVariablesConverter))]
    public IReadOnlyList<AutomationVariableDeclaration>? Variables { get; init; }

    // -----------------------------------------------------------------
    // Graph structure
    // -----------------------------------------------------------------

    /// <summary>
    /// Collection of discrete nodes composing this automation graph.
    /// Each node has a stable, unique identifier and a kind-specific payload.
    /// </summary>
    public IReadOnlyList<AutomationGraphNode> Nodes { get; init; } = Array.Empty<AutomationGraphNode>();

    /// <summary>
    /// Collection of directed edges connecting nodes in the graph.
    /// Edges carry semantic port identifiers derived from execution domain semantics.
    /// </summary>
    public IReadOnlyList<GraphEdge> Edges { get; init; } = Array.Empty<GraphEdge>();

    // -----------------------------------------------------------------
    // Extensibility
    // -----------------------------------------------------------------

    /// <summary>
    /// Additional extensible metadata properties preserved during round-trip serialization.
    /// These are not interpreted by the graph model or validator.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalData { get; init; }
}

