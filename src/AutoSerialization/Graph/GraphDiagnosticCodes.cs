using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Stable diagnostic error and warning codes for automation graph document parsing,
/// serialization, and validation (Issue #9).
/// </summary>
public static class GraphDiagnosticCodes
{
    // Document-level diagnostics

    /// <summary>Graph document contains invalid JSON syntax or parsing failed.</summary>
    public const string InvalidGraphJson = DiagnosticCodes.InvalidGraphJson;

    /// <summary>Graph document is empty or whitespace.</summary>
    public const string EmptyGraphDocument = DiagnosticCodes.EmptyGraphDocument;

    /// <summary>Graph document root is not a JSON object.</summary>
    public const string InvalidGraphDocumentShape = DiagnosticCodes.InvalidGraphDocumentShape;

    /// <summary>Graph document is missing the required formatVersion property.</summary>
    public const string MissingGraphFormatVersion = DiagnosticCodes.MissingGraphFormatVersion;

    /// <summary>Graph document declares an unsupported formatVersion.</summary>
    public const string UnsupportedGraphFormatVersion = DiagnosticCodes.UnsupportedGraphFormatVersion;

    /// <summary>Graph document declares a malformed or invalid formatVersion string.</summary>
    public const string InvalidGraphFormatVersion = DiagnosticCodes.InvalidGraphFormatVersion;

    /// <summary>Graph is missing its required identifier (id).</summary>
    public const string MissingGraphIdentity = DiagnosticCodes.MissingGraphIdentity;

    /// <summary>Graph identifier (id) contains invalid characters or violates naming conventions.</summary>
    public const string InvalidGraphIdentity = DiagnosticCodes.InvalidGraphIdentity;

    /// <summary>Graph document does not declare any nodes (nodes collection is missing or empty).</summary>
    public const string MissingGraphNodes = DiagnosticCodes.MissingGraphNodes;

    // Node-level diagnostics

    /// <summary>A node in the graph is missing its required identifier (id).</summary>
    public const string MissingGraphNodeIdentity = DiagnosticCodes.MissingGraphNodeIdentity;

    /// <summary>A node identifier (id) contains invalid characters or violates naming conventions.</summary>
    public const string InvalidGraphNodeIdentity = DiagnosticCodes.InvalidGraphNodeIdentity;

    /// <summary>Multiple nodes share the same identifier (duplicate node id).</summary>
    public const string DuplicateGraphNodeIdentity = DiagnosticCodes.DuplicateGraphNodeIdentity;

    /// <summary>A node is missing its required kind or type.</summary>
    public const string MissingGraphNodeKind = DiagnosticCodes.MissingGraphNodeKind;

    /// <summary>A node declares an unrecognized or unsupported kind.</summary>
    public const string InvalidGraphNodeKind = DiagnosticCodes.InvalidGraphNodeKind;

    /// <summary>A node is missing required kind-specific properties.</summary>
    public const string MissingRequiredGraphNodeProperty = DiagnosticCodes.MissingRequiredGraphNodeProperty;

    /// <summary>A node contains an illegal self-reference in an edge or control-flow target.</summary>
    public const string SelfReferencingGraphNode = DiagnosticCodes.SelfReferencingGraphNode;

    /// <summary>Graph entrypoint node reference is invalid or points to a non-existent node.</summary>
    public const string InvalidGraphEntrypoint = DiagnosticCodes.InvalidGraphEntrypoint;

    // Edge/connectivity diagnostics

    /// <summary>An edge is missing its required source node identifier.</summary>
    public const string MissingEdgeSource = DiagnosticCodes.MissingEdgeSource;

    /// <summary>An edge is missing its required target node identifier.</summary>
    public const string MissingEdgeTarget = DiagnosticCodes.MissingEdgeTarget;

    /// <summary>An edge references a source node that does not exist in the graph.</summary>
    public const string EdgeSourceNotFound = DiagnosticCodes.EdgeSourceNotFound;

    /// <summary>An edge references a target node that does not exist in the graph.</summary>
    public const string EdgeTargetNotFound = DiagnosticCodes.EdgeTargetNotFound;

    /// <summary>An edge references an invalid or unrecognized port name for a node kind that enforces port semantics.</summary>
    public const string InvalidEdgePort = DiagnosticCodes.InvalidEdgePort;

    /// <summary>Duplicate edge detected (same source node, source port, target node, and target port).</summary>
    public const string DuplicateEdge = DiagnosticCodes.DuplicateEdge;

    // Control-flow diagnostics

    /// <summary>Control flow configuration is inconsistent (missing condition, branch target, or body).</summary>
    public const string InconsistentGraphControlFlow = DiagnosticCodes.InconsistentGraphControlFlow;

    // Reference diagnostics

    /// <summary>A node references another node (in control-flow or edge) that does not exist in the graph.</summary>
    public const string GraphNodeReferenceNotFound = DiagnosticCodes.GraphNodeReferenceNotFound;

    /// <summary>A service reference in an action node is missing or invalid.</summary>
    public const string InvalidGraphServiceReference = DiagnosticCodes.InvalidGraphServiceReference;
}

