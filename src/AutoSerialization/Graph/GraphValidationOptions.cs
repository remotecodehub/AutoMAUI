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

    /// <summary>
    /// When <c>true</c>, validates node type hints, port type descriptors, service metadata types,
    /// and edge value-flow type compatibility (Issue #10). Defaults to <c>true</c>.
    /// </summary>
    public bool ValidateTypes { get; init; } = true;

    /// <summary>
    /// Optional declarative <see cref="AutomationTypeRegistry"/> containing service descriptors,
    /// structured type schemas, and declared variable types used during graph type validation (Issue #10).
    /// </summary>
    public AutomationTypeRegistry? TypeRegistry { get; init; }

    /// <summary>
    /// When <c>true</c>, action and service property nodes must have corresponding service metadata
    /// registered in <see cref="TypeRegistry"/>; missing service/action/property metadata produces
    /// a <see cref="TypeDiagnosticCodes.MissingTypeMetadata"/> error. Defaults to <c>false</c>.
    /// </summary>
    public bool RequireRegisteredServiceMetadata { get; init; } = false;

    /// <summary>
    /// When <c>true</c>, any custom structured type (<c>service/&lt;service-id&gt;/&lt;type-id&gt;</c>)
    /// referenced by nodes or edges must be registered in <see cref="TypeRegistry"/>; unregistered
    /// custom types produce a <see cref="TypeDiagnosticCodes.UnknownPluginType"/> error. Defaults to <c>false</c>.
    /// </summary>
    public bool RequireRegisteredCustomTypes { get; init; } = false;

    /// <summary>
    /// When <c>true</c>, parses and statically type-checks control-flow expressions (<c>condition</c> and
    /// <c>collection</c>) declared on graph nodes (Issue #11). Defaults to <c>true</c>.
    /// </summary>
    public bool ValidateExpressions { get; init; } = true;

    /// <summary>
    /// When <c>true</c>, variable references inside control-flow expressions must be declared in
    /// <see cref="TypeRegistry"/> or graph variable nodes. When <c>null</c> (default), defaults to
    /// <c>true</c> if <see cref="TypeRegistry"/> is provided, and <c>false</c> otherwise.
    /// </summary>
    public bool? RequireDeclaredVariablesInExpressions { get; init; }

    /// <summary>
    /// Optional root <see cref="AutomationManifest"/> providing package-scoped variable and environment declarations
    /// for cross-document validation (Issue #4).
    /// </summary>
    public AutomationManifest? Manifest { get; init; }

    /// <summary>
    /// When <c>true</c>, all <c>variableRead</c> and <c>variableWrite</c> nodes must reference variables declared
    /// in <see cref="AutomationGraphDocument.Variables"/>, <see cref="Manifest"/>, or <see cref="TypeRegistry"/>.
    /// When <c>null</c> (default), defaults to <c>true</c> when <see cref="Manifest"/> is provided.
    /// </summary>
    public bool? RequireDeclaredVariables { get; init; }
}


