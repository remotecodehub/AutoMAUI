using System.Text.Json.Serialization;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Root serialized document model for automation scripts (stored typically under automation/scripts/*.json).
/// Represents automation intent, node topology, dependencies, and control-flow without embedding executable code.
/// </summary>
public sealed record AutomationScriptDocument
{
    /// <summary>
    /// Optional schema URL for JSON schema validation.
    /// </summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>
    /// Package format version string (e.g. "0.1").
    /// Subordinate to the overall package format version policy (Issue #16).
    /// </summary>
    public string FormatVersion { get; init; } = PackageFormatVersion.Current;

    /// <summary>
    /// Unique identifier for this script document (e.g. "main", "process_invoices").
    /// </summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// Optional human-readable display name.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Optional human-readable description of what this automation script performs.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Optional semantic version of the script definition.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>
    /// Identifier of the entrypoint or starting node in this script.
    /// If null or omitted, defaults to the first node in the <see cref="Nodes"/> collection or lowest <see cref="AutomationScriptNode.Order"/>.
    /// </summary>
    public string? EntrypointNodeId { get; init; }

    /// <summary>
    /// Local automation variables declared within the scope of this script.
    /// </summary>
    [JsonConverter(typeof(AutomationVariablesConverter))]
    public IReadOnlyList<AutomationVariableDeclaration>? Variables { get; init; }

    /// <summary>
    /// Collection of discrete nodes that compose this automation script.
    /// </summary>
    public IReadOnlyList<AutomationScriptNode> Nodes { get; init; } = Array.Empty<AutomationScriptNode>();

    /// <summary>
    /// Optional explicit transitions/edges connecting nodes in the script.
    /// </summary>
    public IReadOnlyList<ScriptTransition>? Transitions { get; init; }

    /// <summary>
    /// Additional extensible metadata properties.
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object?>? AdditionalData { get; init; }
}

