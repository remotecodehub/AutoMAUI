using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Stable diagnostic error and warning codes for automation script parsing, serialization, and validation (Issue #3).
/// </summary>
public static class ScriptDiagnosticCodes
{
    /// <summary>Script document contains invalid JSON syntax or parsing failed.</summary>
    public const string InvalidScriptJson = DiagnosticCodes.InvalidScriptJson;

    /// <summary>Script document is empty or whitespace.</summary>
    public const string EmptyScriptDocument = DiagnosticCodes.EmptyScriptDocument;

    /// <summary>Script document root is not a JSON object.</summary>
    public const string InvalidScriptDocumentShape = DiagnosticCodes.InvalidScriptDocumentShape;

    /// <summary>Script document is missing the required formatVersion property.</summary>
    public const string MissingScriptFormatVersion = DiagnosticCodes.MissingScriptFormatVersion;

    /// <summary>Script document declares an unsupported formatVersion.</summary>
    public const string UnsupportedScriptFormatVersion = DiagnosticCodes.UnsupportedScriptFormatVersion;

    /// <summary>Script document declares a malformed or invalid formatVersion string.</summary>
    public const string InvalidScriptFormatVersion = DiagnosticCodes.InvalidScriptFormatVersion;

    /// <summary>Script is missing its required identifier (id).</summary>
    public const string MissingScriptIdentity = DiagnosticCodes.MissingScriptIdentity;

    /// <summary>Script identifier (id) contains invalid characters or violates naming conventions.</summary>
    public const string InvalidScriptIdentity = DiagnosticCodes.InvalidScriptIdentity;

    /// <summary>Script document does not declare any nodes (nodes collection is missing or empty).</summary>
    public const string MissingScriptNodes = DiagnosticCodes.MissingScriptNodes;

    /// <summary>A node in the script is missing its required identifier (id).</summary>
    public const string MissingNodeIdentity = DiagnosticCodes.MissingNodeIdentity;

    /// <summary>A node identifier (id) contains invalid characters or violates naming conventions.</summary>
    public const string InvalidNodeIdentity = DiagnosticCodes.InvalidNodeIdentity;

    /// <summary>Multiple nodes share the same identifier (duplicate node id).</summary>
    public const string DuplicateNodeIdentity = DiagnosticCodes.DuplicateNodeIdentity;

    /// <summary>A node is missing its required kind or type.</summary>
    public const string MissingNodeKind = DiagnosticCodes.MissingNodeKind;

    /// <summary>A node declares an unrecognized, unsupported, or invalid kind.</summary>
    public const string InvalidNodeKind = DiagnosticCodes.InvalidNodeKind;

    /// <summary>A node references another node that does not exist in the script document.</summary>
    public const string NodeReferenceNotFound = DiagnosticCodes.NodeReferenceNotFound;

    /// <summary>A circular dependency was detected in node execution dependencies.</summary>
    public const string CircularDependencyDetected = DiagnosticCodes.CircularDependencyDetected;

    /// <summary>Execution order, sequence indices, or step transitions are invalid or conflicting.</summary>
    public const string InvalidExecutionOrder = DiagnosticCodes.InvalidExecutionOrder;

    /// <summary>Control flow structure is inconsistent (e.g. condition missing branches, loop missing body).</summary>
    public const string InconsistentControlFlow = DiagnosticCodes.InconsistentControlFlow;

    /// <summary>Node parameter mapping is invalid or malformed.</summary>
    public const string InvalidNodeParameter = DiagnosticCodes.InvalidNodeParameter;

    /// <summary>Service action node specifies missing or invalid service or action identifier.</summary>
    public const string InvalidServiceReference = DiagnosticCodes.InvalidServiceReference;

    /// <summary>Script variable declaration has an invalid name or unsupported type.</summary>
    public const string InvalidScriptVariable = DiagnosticCodes.InvalidScriptVariable;

    /// <summary>Duplicate script variable name declared.</summary>
    public const string DuplicateScriptVariable = DiagnosticCodes.DuplicateScriptVariable;

    /// <summary>A node contains an illegal self-reference (e.g. depending on itself or next pointing to itself).</summary>
    public const string SelfReferencingNode = DiagnosticCodes.SelfReferencingNode;

    /// <summary>Script entrypoint or start node reference is invalid or points to a non-existent node.</summary>
    public const string InvalidScriptEntrypoint = DiagnosticCodes.InvalidScriptEntrypoint;

    /// <summary>A required property for a specific node kind is missing.</summary>
    public const string MissingRequiredNodeProperty = DiagnosticCodes.MissingRequiredNodeProperty;
}

