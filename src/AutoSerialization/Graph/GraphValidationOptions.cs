using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Configuration options controlling the behavior of <see cref="AutomationGraphValidator"/>.
/// </summary>
public sealed class GraphValidationOptions
{
    /// <summary>
    /// Path or label used in diagnostics to identify the source of the graph being validated.
    /// Corresponds to the file path or archive entry path (e.g. "automation/graph.json").
    /// </summary>
    public string? SourcePath { get; init; }

    /// <summary>
    /// Whether to validate the <c>formatVersion</c> field against the supported version policy.
    /// Defaults to <c>true</c>.
    /// </summary>
    public bool ValidateFormatVersion { get; init; } = true;

    /// <summary>
    /// The set of supported format versions to validate against.
    /// Defaults to <see cref="PackageFormatVersion.SupportedVersions"/>.
    /// </summary>
    public IReadOnlySet<string> SupportedFormatVersions { get; init; } = PackageFormatVersion.SupportedVersions;

    /// <summary>
    /// Optional migrators to consult when an older format version is encountered.
    /// Defaults to <c>null</c> (no migrators).
    /// </summary>
    public IEnumerable<IPackageFormatMigrator>? Migrators { get; init; }

    /// <summary>
    /// Whether to require the graph to declare at least one node.
    /// Defaults to <c>true</c>. Set to <c>false</c> only for partial/template graphs.
    /// </summary>
    public bool RequireNodes { get; init; } = true;

    /// <summary>
    /// Whether to require the graph to declare an explicit entrypoint node ID.
    /// Defaults to <c>false</c> (entrypoint defaults to first node).
    /// </summary>
    public bool RequireEntrypointNode { get; init; } = false;

    /// <summary>
    /// The set of allowed node kinds. Defaults to <see cref="GraphNodeKinds.All"/>.
    /// When <see cref="AllowUnknownNodeKinds"/> is <c>false</c>, node kinds not in this set produce
    /// an error diagnostic.
    /// </summary>
    public IReadOnlySet<string>? AllowedNodeKinds { get; init; }

    /// <summary>
    /// When <c>true</c>, unknown node kinds produce a warning instead of an error, allowing the
    /// graph document to be validated structurally even when encountering extension-defined kinds.
    /// Defaults to <c>false</c> (unknown kinds are errors).
    /// </summary>
    public bool AllowUnknownNodeKinds { get; init; } = false;

    /// <summary>
    /// When <c>true</c>, semantic port validation is applied to edges connecting control-flow nodes,
    /// verifying that the <see cref="GraphEdge.SourcePort"/> matches the expected outgoing ports for
    /// the source node's kind. Defaults to <c>true</c>.
    /// </summary>
    public bool ValidateEdgePorts { get; init; } = true;
}

