using System.Text.Json;
using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Implements deterministic, side-effect-free validation of automation graph documents.
/// Validates document structure, node identity and kinds, edge connectivity, control-flow consistency,
/// and reference integrity — without executing code, loading assemblies, or accessing secrets.
/// </summary>
public sealed class AutomationGraphValidator : IAutomationGraphValidator
{
    private static readonly Regex IdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_.-]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> DisallowedSecretFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "value", "secretValue", "password", "token", "apiKey", "credential", "secret"
    };

    // -----------------------------------------------------------------
    // Public overloads
    // -----------------------------------------------------------------

    /// <inheritdoc/>
    public PackageValidationResult Validate(
        AutomationGraphDocument graph,
        GraphValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        options ??= new GraphValidationOptions();

        var result = new PackageValidationResult();

        // 1. Format version
        ValidateFormatVersion(graph.FormatVersion, options, result);

        // 2. Graph identity
        ValidateGraphIdentity(graph, options, result);

        // 2b. Variable declarations, scopes, environment bindings, and cross-document checks (Issue #4)
        bool hasVariableContext = graph.Variables != null || options.Manifest != null || options.RequireDeclaredVariables == true;
        var effectiveOptions = options;
        if (hasVariableContext && options.TypeRegistry == null)
        {
            effectiveOptions = new GraphValidationOptions
            {
                SourcePath = options.SourcePath,
                ValidateFormatVersion = options.ValidateFormatVersion,
                SupportedFormatVersions = options.SupportedFormatVersions,
                Migrators = options.Migrators,
                RequireNodes = options.RequireNodes,
                RequireEntrypointNode = options.RequireEntrypointNode,
                AllowedNodeKinds = options.AllowedNodeKinds,
                AllowUnknownNodeKinds = options.AllowUnknownNodeKinds,
                ValidateEdgePorts = options.ValidateEdgePorts,
                ValidateTypes = options.ValidateTypes,
                TypeRegistry = new AutomationTypeRegistry(),
                RequireRegisteredServiceMetadata = options.RequireRegisteredServiceMetadata,
                RequireRegisteredCustomTypes = options.RequireRegisteredCustomTypes,
                ValidateExpressions = options.ValidateExpressions,
                RequireDeclaredVariablesInExpressions = options.RequireDeclaredVariablesInExpressions ?? (options.Manifest != null || options.RequireDeclaredVariables == true ? true : false),
                Manifest = options.Manifest,
                RequireDeclaredVariables = options.RequireDeclaredVariables
            };
        }

        AutomationVariableValidator.ValidateGraphVariablesInto(
            graph,
            result,
            effectiveOptions.Manifest,
            effectiveOptions.TypeRegistry,
            effectiveOptions.RequireDeclaredVariables ?? (effectiveOptions.Manifest != null),
            effectiveOptions.SourcePath ?? "automation/graph.json");

        options = effectiveOptions;

        // 3. Nodes collection
        if (graph.Nodes == null || graph.Nodes.Count == 0)
        {
            if (options.RequireNodes)
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingGraphNodes,
                    "Graph document does not contain any nodes. At least one node is required.",
                    options.SourcePath);
            }

            // Cannot validate connectivity without nodes — return early
            return result;
        }

        // 4. Node identity and uniqueness
        var nodeMap = BuildNodeMap(graph.Nodes, options, result);

        // 5. Node kinds and kind-specific properties
        var allowedKinds = options.AllowedNodeKinds ?? GraphNodeKinds.All;
        foreach (var node in graph.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) continue; // already reported
            ValidateNode(node, allowedKinds, options, result);
        }

        // 6. Entrypoint
        ValidateEntrypoint(graph, nodeMap, options, result);

        // 7. Control-flow node reference validation
        ValidateControlFlowReferences(graph.Nodes, nodeMap, options, result);

        // 7b. Control-flow expression syntax and type validation (Issue #11)
        if (options.ValidateExpressions)
        {
            ValidateControlFlowExpressions(graph, options, result);
        }

        // 8. Edges
        if (graph.Edges != null && graph.Edges.Count > 0)
        {
            ValidateEdges(graph.Edges, nodeMap, options, result);
        }

        // 9. Structural cycle detection
        // Note: cycles through loop-body edges are permitted (they represent the loop back-edge).
        // Only cycles through non-loop edges on the dependsOn / sequential path are flagged.
        // For graph v0 we check for cycles only in non-loop control-flow edges.
        DetectProhibitedCycles(graph, nodeMap, options, result);

        return result;
    }

    /// <inheritdoc/>
    public PackageValidationResult Validate(
        string graphJsonText,
        GraphValidationOptions? options = null)
    {
        options ??= new GraphValidationOptions();
        var result = new PackageValidationResult();

        if (string.IsNullOrWhiteSpace(graphJsonText))
        {
            result.AddError(
                GraphDiagnosticCodes.EmptyGraphDocument,
                "Graph document is empty or whitespace.",
                options.SourcePath);
            return result;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(graphJsonText, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            result.AddError(
                GraphDiagnosticCodes.InvalidGraphJson,
                $"Graph document contains invalid JSON: {ex.Message}",
                options.SourcePath);
            return result;
        }

        using (doc)
        {
            return Validate(doc, options);
        }
    }

    /// <inheritdoc/>
    public PackageValidationResult Validate(
        JsonDocument document,
        GraphValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new GraphValidationOptions();

        var result = new PackageValidationResult();

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            result.AddError(
                GraphDiagnosticCodes.InvalidGraphDocumentShape,
                $"Graph document root must be a JSON object, but found {document.RootElement.ValueKind}.",
                options.SourcePath);
            return result;
        }

        // Structural check for forbidden secret values in raw JSON
        CheckJsonElementForSecretValues(document.RootElement, options, result);

        try
        {
            string rawJson = document.RootElement.GetRawText();
            var graph = AutomationGraphSerializer.Deserialize(rawJson);
            var semanticResult = Validate(graph, options);
            foreach (var diag in semanticResult.Diagnostics)
            {
                result.AddDiagnostic(diag);
            }
        }
        catch (JsonException ex)
        {
            result.AddError(
                GraphDiagnosticCodes.InvalidGraphJson,
                $"Failed to deserialize automation graph: {ex.Message}",
                options.SourcePath);
        }

        return result;
    }

    // -----------------------------------------------------------------
    // Private — format version
    // -----------------------------------------------------------------

    private static void ValidateFormatVersion(
        string formatVersion,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        if (!options.ValidateFormatVersion) return;

        if (string.IsNullOrWhiteSpace(formatVersion))
        {
            result.AddError(
                GraphDiagnosticCodes.MissingGraphFormatVersion,
                "Graph document is missing required property 'formatVersion'.",
                options.SourcePath);
            return;
        }

        var compat = PackageFormatPolicy.CheckCompatibility(
            formatVersion,
            options.SupportedFormatVersions,
            options.Migrators,
            options.SourcePath);

        if (!compat.IsCompatible && compat.Diagnostic != null)
        {
            // Map generic format version diagnostic codes to graph-specific codes
            string code = compat.Diagnostic.Code switch
            {
                DiagnosticCodes.MissingFormatVersion => GraphDiagnosticCodes.MissingGraphFormatVersion,
                DiagnosticCodes.UnsupportedFormatVersion => GraphDiagnosticCodes.UnsupportedGraphFormatVersion,
                DiagnosticCodes.InvalidFormatVersion => GraphDiagnosticCodes.InvalidGraphFormatVersion,
                DiagnosticCodes.UnsupportedOlderFormatVersion => GraphDiagnosticCodes.UnsupportedGraphFormatVersion,
                DiagnosticCodes.UnsupportedIntermediateFormatVersion => GraphDiagnosticCodes.UnsupportedGraphFormatVersion,
                _ => compat.Diagnostic.Code
            };

            result.AddError(code, compat.Diagnostic.Message, compat.Diagnostic.Path);
        }
    }

    // -----------------------------------------------------------------
    // Private — graph identity
    // -----------------------------------------------------------------

    private static void ValidateGraphIdentity(
        AutomationGraphDocument graph,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(graph.Id))
        {
            result.AddError(
                GraphDiagnosticCodes.MissingGraphIdentity,
                "Graph document is missing required identifier 'id'.",
                options.SourcePath);
        }
        else if (!IdentifierRegex.IsMatch(graph.Id))
        {
            result.AddError(
                GraphDiagnosticCodes.InvalidGraphIdentity,
                $"Graph identifier '{graph.Id}' is invalid. Identifier must contain only letters, numbers, underscores, hyphens, and dots.",
                graph.Id);
        }
    }

    // -----------------------------------------------------------------
    // Private — node map (identity + uniqueness)
    // -----------------------------------------------------------------

    private static Dictionary<string, AutomationGraphNode> BuildNodeMap(
        IReadOnlyList<AutomationGraphNode> nodes,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        var nodeMap = new Dictionary<string, AutomationGraphNode>(StringComparer.Ordinal);
        var seenCaseInsensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingGraphNodeIdentity,
                    "A node in the graph is missing its required identifier 'id'.",
                    options.SourcePath);
                continue;
            }

            if (!IdentifierRegex.IsMatch(node.Id))
            {
                result.AddError(
                    GraphDiagnosticCodes.InvalidGraphNodeIdentity,
                    $"Node identifier '{node.Id}' is invalid. Node identifiers must contain only letters, numbers, underscores, hyphens, and dots.",
                    node.Id);
                continue;
            }

            if (!nodeMap.TryAdd(node.Id, node))
            {
                result.AddError(
                    GraphDiagnosticCodes.DuplicateGraphNodeIdentity,
                    $"Duplicate node identifier '{node.Id}' found in graph document.",
                    node.Id);
            }
            else if (!seenCaseInsensitive.Add(node.Id))
            {
                result.AddError(
                    GraphDiagnosticCodes.DuplicateGraphNodeIdentity,
                    $"Node identifier '{node.Id}' conflicts with another node differing only in casing.",
                    node.Id);
            }

            // Check for secret values in additional data
            if (node.AdditionalData != null)
            {
                foreach (var kvp in node.AdditionalData)
                {
                    if (DisallowedSecretFieldNames.Contains(kvp.Key))
                    {
                        result.AddError(
                            DiagnosticCodes.SecretValueNotAllowed,
                            $"Graph node '{node.Id}' must not store secret values or credentials (property '{kvp.Key}' found).",
                            node.Id);
                    }
                }
            }
        }

        return nodeMap;
    }

    // -----------------------------------------------------------------
    // Private — node kind and kind-specific validation
    // -----------------------------------------------------------------

    private static void ValidateNode(
        AutomationGraphNode node,
        IReadOnlySet<string> allowedKinds,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(node.Kind))
        {
            result.AddError(
                GraphDiagnosticCodes.MissingGraphNodeKind,
                $"Node '{node.Id}' is missing required property 'kind'.",
                node.Id);
            return;
        }

        // Kind validation
        bool isKnownKind = allowedKinds.Contains(node.Kind);
        bool isBuiltInKind = GraphNodeKinds.All.Contains(node.Kind);

        if (!isKnownKind)
        {
            if (!options.AllowUnknownNodeKinds)
            {
                result.AddError(
                    GraphDiagnosticCodes.InvalidGraphNodeKind,
                    $"Node '{node.Id}' specifies unrecognized kind '{node.Kind}'. Supported kinds: {string.Join(", ", allowedKinds)}.",
                    node.Id);
            }
            else
            {
                result.AddWarning(
                    GraphDiagnosticCodes.InvalidGraphNodeKind,
                    $"Node '{node.Id}' specifies an unknown kind '{node.Kind}'. This kind is not part of the standard built-in set.",
                    node.Id);
            }
            return; // Cannot validate kind-specific required fields for an unknown kind
        }

        // Kind-specific required property validation
        ValidateNodeKindSpecificProperties(node, options, result);

        // Type metadata validation (Issue #10)
        if (options.ValidateTypes)
        {
            ValidateNodeTypeMetadata(node, options, result);
        }
    }

    private static void ValidateNodeKindSpecificProperties(
        AutomationGraphNode node,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // Action nodes require a service reference
        if (string.Equals(node.Kind, GraphNodeKinds.Action, StringComparison.OrdinalIgnoreCase))
        {
            if (node.Service == null)
            {
                result.AddError(
                    GraphDiagnosticCodes.InvalidGraphServiceReference,
                    $"Action node '{node.Id}' must specify a 'service' reference.",
                    node.Id);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(node.Service.ServiceId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.InvalidGraphServiceReference,
                        $"Action node '{node.Id}' service reference must specify a non-empty 'serviceId'.",
                        node.Id);
                }

                if (string.IsNullOrWhiteSpace(node.Service.ActionId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.InvalidGraphServiceReference,
                        $"Action node '{node.Id}' service reference must specify a non-empty 'actionId'.",
                        node.Id);
                }
            }
        }

        // Property nodes require a property reference
        if (string.Equals(node.Kind, GraphNodeKinds.Property, StringComparison.OrdinalIgnoreCase))
        {
            if (node.Property == null || string.IsNullOrWhiteSpace(node.Property.PropertyId))
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingRequiredGraphNodeProperty,
                    $"Property node '{node.Id}' must specify a 'property' reference with a non-empty 'propertyId'.",
                    node.Id);
            }
        }

        // Variable read/write nodes require a variable reference
        if (string.Equals(node.Kind, GraphNodeKinds.VariableRead, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.OrdinalIgnoreCase))
        {
            if (node.Variable == null || string.IsNullOrWhiteSpace(node.Variable.VariableName))
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingRequiredGraphNodeProperty,
                    $"Variable node '{node.Id}' (kind: {node.Kind}) must specify a 'variable' reference with a non-empty 'variableName'.",
                    node.Id);
            }
        }

        // Condition nodes require a controlFlow with a condition expression and at least one branch target
        if (string.Equals(node.Kind, GraphNodeKinds.Condition, StringComparison.OrdinalIgnoreCase))
        {
            if (node.ControlFlow == null || string.IsNullOrWhiteSpace(node.ControlFlow.Condition))
            {
                result.AddError(
                    GraphDiagnosticCodes.InconsistentGraphControlFlow,
                    $"Condition node '{node.Id}' must declare a 'condition' expression in its controlFlow configuration.",
                    node.Id);
            }

            if (node.ControlFlow != null)
            {
                bool hasTarget =
                    !string.IsNullOrWhiteSpace(node.ControlFlow.ThenNodeId) ||
                    !string.IsNullOrWhiteSpace(node.ControlFlow.ElseNodeId) ||
                    (node.ControlFlow.Branches != null && node.ControlFlow.Branches.Count > 0);

                if (!hasTarget)
                {
                    result.AddError(
                        GraphDiagnosticCodes.InconsistentGraphControlFlow,
                        $"Condition node '{node.Id}' must specify at least one branch target ('thenNodeId', 'elseNodeId', or 'branches').",
                        node.Id);
                }
            }
        }

        // Loop nodes require a controlFlow with a bodyNodeId
        if (string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase))
        {
            if (node.ControlFlow == null || string.IsNullOrWhiteSpace(node.ControlFlow.BodyNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.InconsistentGraphControlFlow,
                    $"Loop node '{node.Id}' must specify a 'bodyNodeId' in its controlFlow configuration.",
                    node.Id);
            }

            if (node.ControlFlow != null && !string.IsNullOrWhiteSpace(node.ControlFlow.LoopKind))
            {
                if (!GraphNodeKinds.LoopKinds.Contains(node.ControlFlow.LoopKind))
                {
                    result.AddError(
                        GraphDiagnosticCodes.InconsistentGraphControlFlow,
                        $"Loop node '{node.Id}' specifies unsupported loopKind '{node.ControlFlow.LoopKind}'. Supported: {string.Join(", ", GraphNodeKinds.LoopKinds)}.",
                        node.Id);
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // Private — entrypoint
    // -----------------------------------------------------------------

    private static void ValidateEntrypoint(
        AutomationGraphDocument graph,
        Dictionary<string, AutomationGraphNode> nodeMap,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        if (!string.IsNullOrEmpty(graph.EntrypointNodeId))
        {
            if (!nodeMap.ContainsKey(graph.EntrypointNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.InvalidGraphEntrypoint,
                    $"Graph specifies entrypointNodeId '{graph.EntrypointNodeId}', but no node with this identifier exists in the graph.",
                    graph.EntrypointNodeId);
            }
        }
        else if (options.RequireEntrypointNode)
        {
            result.AddError(
                GraphDiagnosticCodes.InvalidGraphEntrypoint,
                "Graph document is missing the required entrypointNodeId.",
                options.SourcePath);
        }
    }

    // -----------------------------------------------------------------
    // Private — control-flow node reference validation
    // -----------------------------------------------------------------

    private static void ValidateControlFlowReferences(
        IReadOnlyList<AutomationGraphNode> nodes,
        Dictionary<string, AutomationGraphNode> nodeMap,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var node in nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) continue;
            if (node.ControlFlow == null) continue;

            var cf = node.ControlFlow;

            // ThenNodeId
            if (!string.IsNullOrEmpty(cf.ThenNodeId))
            {
                if (string.Equals(cf.ThenNodeId, node.Id, StringComparison.Ordinal))
                {
                    result.AddError(
                        GraphDiagnosticCodes.SelfReferencingGraphNode,
                        $"Node '{node.Id}' cannot specify itself as thenNodeId.",
                        node.Id);
                }
                else if (!nodeMap.ContainsKey(cf.ThenNodeId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.GraphNodeReferenceNotFound,
                        $"Node '{node.Id}' references non-existent thenNodeId '{cf.ThenNodeId}'.",
                        node.Id);
                }
            }

            // ElseNodeId
            if (!string.IsNullOrEmpty(cf.ElseNodeId))
            {
                if (string.Equals(cf.ElseNodeId, node.Id, StringComparison.Ordinal))
                {
                    result.AddError(
                        GraphDiagnosticCodes.SelfReferencingGraphNode,
                        $"Node '{node.Id}' cannot specify itself as elseNodeId.",
                        node.Id);
                }
                else if (!nodeMap.ContainsKey(cf.ElseNodeId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.GraphNodeReferenceNotFound,
                        $"Node '{node.Id}' references non-existent elseNodeId '{cf.ElseNodeId}'.",
                        node.Id);
                }
            }

            // BodyNodeId (loop body)
            if (!string.IsNullOrEmpty(cf.BodyNodeId))
            {
                if (string.Equals(cf.BodyNodeId, node.Id, StringComparison.Ordinal))
                {
                    result.AddError(
                        GraphDiagnosticCodes.SelfReferencingGraphNode,
                        $"Loop node '{node.Id}' cannot specify itself as bodyNodeId.",
                        node.Id);
                }
                else if (!nodeMap.ContainsKey(cf.BodyNodeId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.GraphNodeReferenceNotFound,
                        $"Loop node '{node.Id}' references non-existent bodyNodeId '{cf.BodyNodeId}'.",
                        node.Id);
                }
            }

            // CompletedNodeId
            if (!string.IsNullOrEmpty(cf.CompletedNodeId))
            {
                if (string.Equals(cf.CompletedNodeId, node.Id, StringComparison.Ordinal))
                {
                    result.AddError(
                        GraphDiagnosticCodes.SelfReferencingGraphNode,
                        $"Loop node '{node.Id}' cannot specify itself as completedNodeId.",
                        node.Id);
                }
                else if (!nodeMap.ContainsKey(cf.CompletedNodeId))
                {
                    result.AddError(
                        GraphDiagnosticCodes.GraphNodeReferenceNotFound,
                        $"Loop node '{node.Id}' references non-existent completedNodeId '{cf.CompletedNodeId}'.",
                        node.Id);
                }
            }

            // Branches
            if (cf.Branches != null)
            {
                foreach (var branch in cf.Branches)
                {
                    if (!string.IsNullOrEmpty(branch.TargetNodeId))
                    {
                        if (string.Equals(branch.TargetNodeId, node.Id, StringComparison.Ordinal))
                        {
                            result.AddError(
                                GraphDiagnosticCodes.SelfReferencingGraphNode,
                                $"Branch in node '{node.Id}' cannot target itself.",
                                node.Id);
                        }
                        else if (!nodeMap.ContainsKey(branch.TargetNodeId))
                        {
                            result.AddError(
                                GraphDiagnosticCodes.GraphNodeReferenceNotFound,
                                $"Branch in node '{node.Id}' references non-existent target node '{branch.TargetNodeId}'.",
                                node.Id);
                        }
                    }
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // Private — control-flow expression validation (Issue #11)
    // -----------------------------------------------------------------

    private static void ValidateControlFlowExpressions(
        AutomationGraphDocument graph,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        if (graph.Nodes == null)
            return;

        foreach (var node in graph.Nodes)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.Id) || node.ControlFlow == null)
                continue;

            var cf = node.ControlFlow;

            if (!string.IsNullOrWhiteSpace(cf.Condition))
            {
                bool isMultiBranch =
                    string.Equals(node.Kind, GraphNodeKinds.Condition, StringComparison.OrdinalIgnoreCase) &&
                    cf.Branches != null &&
                    cf.Branches.Count > 0;

                var expectedType = isMultiBranch ? null : AutomationTypeDescriptor.Boolean;
                var conditionResult = ExpressionTypeChecker.Validate(
                    cf.Condition,
                    new ExpressionValidationOptions
                    {
                        TypeRegistry = options.TypeRegistry,
                        GraphDocument = graph,
                        ExpectedResultType = expectedType,
                        RequireDeclaredVariables = options.RequireDeclaredVariablesInExpressions,
                        RequireKnownNodes = true,
                        TargetPath = node.Id
                    });

                foreach (var diag in conditionResult.Diagnostics)
                {
                    result.AddDiagnostic(diag);
                }
            }

            if (!string.IsNullOrWhiteSpace(cf.Collection))
            {
                var collectionResult = ExpressionTypeChecker.Validate(
                    cf.Collection,
                    new ExpressionValidationOptions
                    {
                        TypeRegistry = options.TypeRegistry,
                        GraphDocument = graph,
                        ExpectedResultType = null,
                        RequireDeclaredVariables = options.RequireDeclaredVariablesInExpressions,
                        RequireKnownNodes = true,
                        TargetPath = node.Id
                    });

                foreach (var diag in collectionResult.Diagnostics)
                {
                    result.AddDiagnostic(diag);
                }

                if (collectionResult.IsValid && collectionResult.InferredType is not null)
                {
                    var inferred = collectionResult.InferredType;
                    bool isUntypedObjectWithoutRegistry =
                        options.TypeRegistry is null &&
                        inferred.Kind == AutomationTypeKind.Primitive &&
                        inferred.TypeId == AutomationTypeIdentifiers.Object &&
                        !inferred.IsNullable;

                    if (!isUntypedObjectWithoutRegistry)
                    {
                        if (inferred.Kind != AutomationTypeKind.Collection)
                        {
                            result.AddError(
                                ExpressionDiagnosticCodes.UnsupportedExpressionConversion,
                                $"Loop collection expression '{cf.Collection}' on node '{node.Id}' evaluates to '{inferred}', but a collection type is required.",
                                node.Id);
                        }
                        else if (inferred.IsNullable)
                        {
                            result.AddError(
                                ExpressionDiagnosticCodes.IncompatibleExpressionNullability,
                                $"Loop collection expression '{cf.Collection}' on node '{node.Id}' evaluates to nullable collection type '{inferred}'.",
                                node.Id);
                        }
                    }
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // Private — edge validation
    // -----------------------------------------------------------------

    private static void ValidateEdges(
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, AutomationGraphNode> nodeMap,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // Track seen edges for duplicate detection: (sourceNodeId, sourcePort, targetNodeId, targetPort)
        var seenEdges = new HashSet<(string, string?, string, string?)>();

        foreach (var edge in edges)
        {
            // Required: sourceNodeId
            if (string.IsNullOrWhiteSpace(edge.SourceNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingEdgeSource,
                    "An edge is missing its required 'sourceNodeId'.",
                    options.SourcePath);
                continue;
            }

            // Required: targetNodeId
            if (string.IsNullOrWhiteSpace(edge.TargetNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.MissingEdgeTarget,
                    $"Edge from '{edge.SourceNodeId}' is missing its required 'targetNodeId'.",
                    edge.SourceNodeId);
                continue;
            }

            // Self-reference check
            if (string.Equals(edge.SourceNodeId, edge.TargetNodeId, StringComparison.Ordinal))
            {
                // Self-loops are not permitted unless they are loop body back-edges
                // (loop body back-edges are represented as edges from the body to the loop node).
                // A direct self-loop on the same node is always prohibited.
                result.AddError(
                    GraphDiagnosticCodes.SelfReferencingGraphNode,
                    $"Edge cannot connect node '{edge.SourceNodeId}' to itself.",
                    edge.SourceNodeId);
                continue;
            }

            // Source node existence
            if (!nodeMap.ContainsKey(edge.SourceNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.EdgeSourceNotFound,
                    $"Edge references non-existent source node '{edge.SourceNodeId}'.",
                    edge.SourceNodeId);
            }

            // Target node existence
            if (!nodeMap.ContainsKey(edge.TargetNodeId))
            {
                result.AddError(
                    GraphDiagnosticCodes.EdgeTargetNotFound,
                    $"Edge references non-existent target node '{edge.TargetNodeId}'.",
                    edge.TargetNodeId);
            }

            // Port validation (optional, only when both nodes exist and ValidateEdgePorts is set)
            if (options.ValidateEdgePorts &&
                nodeMap.TryGetValue(edge.SourceNodeId, out var sourceNode) &&
                !string.IsNullOrEmpty(edge.SourcePort))
            {
                ValidateEdgeSourcePort(edge, sourceNode, options, result);
            }

            // Duplicate edge detection
            var edgeKey = (edge.SourceNodeId, edge.SourcePort, edge.TargetNodeId, edge.TargetPort);
            if (!seenEdges.Add(edgeKey))
            {
                result.AddError(
                    GraphDiagnosticCodes.DuplicateEdge,
                    $"Duplicate edge from '{edge.SourceNodeId}' (port: {edge.SourcePort ?? "default"}) " +
                    $"to '{edge.TargetNodeId}' (port: {edge.TargetPort ?? "default"}) detected.",
                    edge.SourceNodeId);
            }

            // Value-flow type compatibility validation (Issue #10)
            if (options.ValidateTypes &&
                nodeMap.TryGetValue(edge.SourceNodeId, out var srcNode) &&
                nodeMap.TryGetValue(edge.TargetNodeId, out var tgtNode))
            {
                ValidateEdgeValueFlowTypes(edge, srcNode, tgtNode, options, result);
            }
        }
    }

    // -----------------------------------------------------------------
    // Private — type metadata & value-flow validation (Issue #10)
    // -----------------------------------------------------------------

    private static readonly HashSet<string> ControlFlowSourcePorts = new(StringComparer.OrdinalIgnoreCase)
    {
        GraphPortNames.Next,
        GraphPortNames.Then,
        GraphPortNames.Else,
        GraphPortNames.Body,
        GraphPortNames.Completed
    };

    private static void ValidateNodeTypeMetadata(
        AutomationGraphNode node,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        var registry = options.TypeRegistry ?? new AutomationTypeRegistry();

        // 1. Validate explicit OutputType if present
        if (node.OutputType != null)
        {
            registry.ValidateTypeDescriptorInto(
                node.OutputType,
                options.RequireRegisteredCustomTypes,
                $"{node.Id}.outputType",
                result);
        }

        // 2. Validate explicit Inputs map if present
        if (node.Inputs != null)
        {
            foreach (var kvp in node.Inputs)
            {
                string portPath = $"{node.Id}.inputs.{kvp.Key}";
                if (kvp.Value != null && kvp.Value.Kind == AutomationTypeKind.Void)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidPortTypeBinding,
                        $"Input port '{kvp.Key}' on node '{node.Id}' cannot declare type 'void'.",
                        portPath);
                }
                else
                {
                    registry.ValidateTypeDescriptorInto(
                        kvp.Value,
                        options.RequireRegisteredCustomTypes,
                        portPath,
                        result);
                }
            }
        }

        // 3. Validate explicit Outputs map if present
        if (node.Outputs != null)
        {
            foreach (var kvp in node.Outputs)
            {
                string portPath = $"{node.Id}.outputs.{kvp.Key}";
                registry.ValidateTypeDescriptorInto(
                    kvp.Value,
                    options.RequireRegisteredCustomTypes,
                    portPath,
                    result);
            }
        }

        // 4. Property node TypeHint & service property metadata
        if (node.Property != null)
        {
            AutomationTypeDescriptor? parsedHint = null;
            if (!string.IsNullOrWhiteSpace(node.Property.TypeHint))
            {
                parsedHint = AutomationTypeDescriptor.ParseOrUnknown(node.Property.TypeHint);
                if (parsedHint.Kind == AutomationTypeKind.Void)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Property node '{node.Id}' cannot declare typeHint 'void'.",
                        $"{node.Id}.property.typeHint");
                }
                else
                {
                    registry.ValidateTypeDescriptorInto(
                        parsedHint,
                        options.RequireRegisteredCustomTypes,
                        $"{node.Id}.property.typeHint",
                        result);
                }
            }

            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Property.ServiceId) &&
                !string.IsNullOrWhiteSpace(node.Property.PropertyId))
            {
                if (options.TypeRegistry.TryGetService(node.Property.ServiceId, out _))
                {
                    if (!options.TypeRegistry.TryResolveServicePropertyType(
                            node.Property.ServiceId,
                            node.Property.PropertyId,
                            out var svcPropType,
                            out var propDiag) && propDiag != null)
                    {
                        result.AddDiagnostic(propDiag);
                    }
                    else if (svcPropType != null)
                    {
                        if (options.RequireRegisteredCustomTypes)
                        {
                            options.TypeRegistry.ValidateTypeDescriptorInto(
                                svcPropType,
                                true,
                                $"{node.Id}.property",
                                result);
                        }

                        if (parsedHint != null && parsedHint.Kind != AutomationTypeKind.Unknown)
                        {
                            var compat = AutomationTypeCompatibility.Evaluate(svcPropType, parsedHint);
                            if (!compat.IsAssignable)
                            {
                                result.AddError(
                                    compat.DiagnosticCode ?? TypeDiagnosticCodes.IncompatibleType,
                                    $"Property node '{node.Id}' typeHint '{parsedHint.ToCanonicalString()}' is incompatible with service property '{node.Property.ServiceId}.{node.Property.PropertyId}' of type '{svcPropType.ToCanonicalString()}': {compat.Message}",
                                    node.Id);
                            }
                        }
                    }
                }
                else if (options.RequireRegisteredServiceMetadata)
                {
                    result.AddError(
                        TypeDiagnosticCodes.MissingTypeMetadata,
                        $"Property node '{node.Id}' references service '{node.Property.ServiceId}', which is not registered in available service metadata.",
                        node.Id);
                }
            }
        }

        // 5. Variable node TypeHint & registered variable metadata
        if (node.Variable != null)
        {
            AutomationTypeDescriptor? parsedHint = null;
            if (!string.IsNullOrWhiteSpace(node.Variable.TypeHint))
            {
                parsedHint = AutomationTypeDescriptor.ParseOrUnknown(node.Variable.TypeHint);
                if (parsedHint.Kind == AutomationTypeKind.Void)
                {
                    result.AddError(
                        TypeDiagnosticCodes.InvalidTypeMetadata,
                        $"Variable node '{node.Id}' cannot declare typeHint 'void'.",
                        $"{node.Id}.variable.typeHint");
                }
                else
                {
                    registry.ValidateTypeDescriptorInto(
                        parsedHint,
                        options.RequireRegisteredCustomTypes,
                        $"{node.Id}.variable.typeHint",
                        result);
                }
            }

            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Variable.VariableName) &&
                options.TypeRegistry.TryGetVariableType(node.Variable.VariableName, out var registeredVarType) &&
                registeredVarType != null &&
                parsedHint != null &&
                parsedHint.Kind != AutomationTypeKind.Unknown)
            {
                bool isWrite = string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.OrdinalIgnoreCase);
                var compat = isWrite
                    ? AutomationTypeCompatibility.Evaluate(parsedHint, registeredVarType)
                    : AutomationTypeCompatibility.Evaluate(registeredVarType, parsedHint);

                if (!compat.IsAssignable)
                {
                    result.AddError(
                        compat.DiagnosticCode ?? TypeDiagnosticCodes.IncompatibleType,
                        $"Variable node '{node.Id}' typeHint '{parsedHint.ToCanonicalString()}' is incompatible with declared variable '{node.Variable.VariableName}' of type '{registeredVarType.ToCanonicalString()}': {compat.Message}",
                        node.Id);
                }
            }
        }

        // 6. Action node service & action metadata validation
        if (string.Equals(node.Kind, GraphNodeKinds.Action, StringComparison.OrdinalIgnoreCase) &&
            node.Service != null &&
            !string.IsNullOrWhiteSpace(node.Service.ServiceId) &&
            !string.IsNullOrWhiteSpace(node.Service.ActionId) &&
            options.TypeRegistry != null)
        {
            if (options.TypeRegistry.TryGetService(node.Service.ServiceId, out var svc) && svc != null)
            {
                var action = svc.Actions?.FirstOrDefault(a =>
                    string.Equals(a.Id, node.Service.ActionId, StringComparison.OrdinalIgnoreCase));

                if (action == null)
                {
                    result.AddError(
                        TypeDiagnosticCodes.MissingTypeMetadata,
                        $"Action node '{node.Id}' references action '{node.Service.ActionId}', which was not found on service '{node.Service.ServiceId}'.",
                        node.Id);
                }
                else if (options.RequireRegisteredCustomTypes)
                {
                    if (action.Parameters != null)
                    {
                        foreach (var param in action.Parameters)
                        {
                            var paramType = AutomationTypeDescriptor.FromPublicTypeDescriptor(param.Type);
                            options.TypeRegistry.ValidateTypeDescriptorInto(
                                paramType,
                                true,
                                $"{node.Id}.parameters.{param.Name}",
                                result);
                        }
                    }

                    if (action.Output != null)
                    {
                        var outType = AutomationTypeDescriptor.FromPublicTypeDescriptor(action.Output.Type);
                        options.TypeRegistry.ValidateTypeDescriptorInto(
                            outType,
                            true,
                            $"{node.Id}.output",
                            result);
                    }
                }
            }
            else if (options.RequireRegisteredServiceMetadata)
            {
                result.AddError(
                    TypeDiagnosticCodes.MissingTypeMetadata,
                    $"Action node '{node.Id}' references service '{node.Service.ServiceId}', which is not registered in available service metadata.",
                    node.Id);
            }
        }
    }

    private static void ValidateEdgeValueFlowTypes(
        GraphEdge edge,
        AutomationGraphNode sourceNode,
        AutomationGraphNode targetNode,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // Skip pure control-flow edges (e.g., next, then, else, body, completed)
        if (!string.IsNullOrWhiteSpace(edge.SourcePort) && ControlFlowSourcePorts.Contains(edge.SourcePort))
        {
            return;
        }

        // Control-flow source nodes without explicit output types represent control-flow transitions
        if (IsPureControlFlowNode(sourceNode) &&
            sourceNode.OutputType == null &&
            (sourceNode.Outputs == null || sourceNode.Outputs.Count == 0))
        {
            return;
        }

        var sourceType = TryResolveNodeOutputType(sourceNode, edge.SourcePort, options, result);
        var targetType = TryResolveNodeInputType(targetNode, edge.TargetPort, sourceType, options, result);

        if (sourceType == null || targetType == null)
        {
            return;
        }

        // An unported edge (sourcePort == null && targetPort == null) from a void action is treated as sequential control-flow
        // unless the user explicitly specified data ports.
        if (sourceType.Kind == AutomationTypeKind.Void &&
            string.IsNullOrWhiteSpace(edge.SourcePort) &&
            string.IsNullOrWhiteSpace(edge.TargetPort))
        {
            return;
        }

        var compat = AutomationTypeCompatibility.Evaluate(sourceType, targetType);
        if (!compat.IsAssignable)
        {
            result.AddError(
                compat.DiagnosticCode ?? TypeDiagnosticCodes.IncompatibleType,
                $"Incompatible value flow on edge from '{edge.SourceNodeId}' (type '{sourceType.ToCanonicalString()}') to '{edge.TargetNodeId}' (type '{targetType.ToCanonicalString()}'): {compat.Message}",
                $"{edge.SourceNodeId}->{edge.TargetNodeId}");
        }
    }

    private static bool IsPureControlFlowNode(AutomationGraphNode node) =>
        string.Equals(node.Kind, GraphNodeKinds.Sequence, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(node.Kind, GraphNodeKinds.Condition, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(node.Kind, GraphNodeKinds.Return, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(node.Kind, GraphNodeKinds.Terminate, StringComparison.OrdinalIgnoreCase);

    private static AutomationTypeDescriptor? TryResolveNodeOutputType(
        AutomationGraphNode node,
        string? sourcePort,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // 1. Explicit node Outputs dictionary
        if (node.Outputs != null && node.Outputs.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(sourcePort))
            {
                foreach (var kvp in node.Outputs)
                {
                    if (string.Equals(kvp.Key, sourcePort, StringComparison.OrdinalIgnoreCase))
                    {
                        return kvp.Value;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(sourcePort) ||
                string.Equals(sourcePort, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sourcePort, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sourcePort, "result", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var kvp in node.Outputs)
                {
                    if (string.Equals(kvp.Key, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(kvp.Key, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(kvp.Key, "result", StringComparison.OrdinalIgnoreCase))
                    {
                        return kvp.Value;
                    }
                }

                if (node.Outputs.Count == 1)
                {
                    return node.Outputs.Values.First();
                }
            }

            if (!string.IsNullOrWhiteSpace(sourcePort))
            {
                result.AddError(
                    TypeDiagnosticCodes.InvalidPortTypeBinding,
                    $"Output port '{sourcePort}' was not found on node '{node.Id}'.",
                    $"{node.Id}.{sourcePort}");
                return null;
            }
        }

        // 2. Explicit primary OutputType on node
        if (node.OutputType != null)
        {
            return node.OutputType;
        }

        // 3. Property node
        if (string.Equals(node.Kind, GraphNodeKinds.Property, StringComparison.OrdinalIgnoreCase) && node.Property != null)
        {
            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Property.ServiceId) &&
                !string.IsNullOrWhiteSpace(node.Property.PropertyId) &&
                options.TypeRegistry.TryResolveServicePropertyType(
                    node.Property.ServiceId,
                    node.Property.PropertyId,
                    out var svcPropType,
                    out _))
            {
                return svcPropType;
            }

            if (!string.IsNullOrWhiteSpace(node.Property.TypeHint))
            {
                return AutomationTypeDescriptor.ParseOrUnknown(node.Property.TypeHint);
            }
        }

        // 4. Variable node
        if ((string.Equals(node.Kind, GraphNodeKinds.VariableRead, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.OrdinalIgnoreCase)) &&
            node.Variable != null)
        {
            if (!string.IsNullOrWhiteSpace(node.Variable.TypeHint))
            {
                return AutomationTypeDescriptor.ParseOrUnknown(node.Variable.TypeHint);
            }

            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Variable.VariableName) &&
                options.TypeRegistry.TryGetVariableType(node.Variable.VariableName, out var varType))
            {
                return varType;
            }
        }

        // 5. Action node resolved via ServiceDescriptor
        if (string.Equals(node.Kind, GraphNodeKinds.Action, StringComparison.OrdinalIgnoreCase) &&
            node.Service != null &&
            !string.IsNullOrWhiteSpace(node.Service.ServiceId) &&
            !string.IsNullOrWhiteSpace(node.Service.ActionId) &&
            options.TypeRegistry != null &&
            options.TypeRegistry.TryGetService(node.Service.ServiceId, out _))
        {
            if (options.TypeRegistry.TryResolveActionOutputType(
                    node.Service.ServiceId,
                    node.Service.ActionId,
                    sourcePort,
                    out var actionOutType,
                    out var outDiag))
            {
                return actionOutType;
            }

            if (outDiag != null)
            {
                result.AddDiagnostic(outDiag);
            }
        }

        return null;
    }

    private static AutomationTypeDescriptor? TryResolveNodeInputType(
        AutomationGraphNode node,
        string? targetPort,
        AutomationTypeDescriptor? resolvedSourceType,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // 1. Explicit node Inputs dictionary
        if (node.Inputs != null && node.Inputs.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(targetPort))
            {
                foreach (var kvp in node.Inputs)
                {
                    if (string.Equals(kvp.Key, targetPort, StringComparison.OrdinalIgnoreCase))
                    {
                        return kvp.Value;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(targetPort) ||
                string.Equals(targetPort, GraphPortNames.Input, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(targetPort, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var kvp in node.Inputs)
                {
                    if (string.Equals(kvp.Key, GraphPortNames.Input, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(kvp.Key, GraphPortNames.Value, StringComparison.OrdinalIgnoreCase))
                    {
                        return kvp.Value;
                    }
                }

                if (node.Inputs.Count == 1)
                {
                    return node.Inputs.Values.First();
                }
            }

            if (!string.IsNullOrWhiteSpace(targetPort))
            {
                result.AddError(
                    TypeDiagnosticCodes.InvalidPortTypeBinding,
                    $"Input port '{targetPort}' was not found on node '{node.Id}'.",
                    $"{node.Id}.{targetPort}");
                return null;
            }
        }

        // 2. VariableWrite node
        if (string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.OrdinalIgnoreCase) &&
            node.Variable != null)
        {
            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Variable.VariableName) &&
                options.TypeRegistry.TryGetVariableType(node.Variable.VariableName, out var varType))
            {
                return varType;
            }

            if (!string.IsNullOrWhiteSpace(node.Variable.TypeHint))
            {
                return AutomationTypeDescriptor.ParseOrUnknown(node.Variable.TypeHint);
            }
        }

        // 3. Property node (if targeted as a property write)
        if (string.Equals(node.Kind, GraphNodeKinds.Property, StringComparison.OrdinalIgnoreCase) &&
            node.Property != null)
        {
            if (options.TypeRegistry != null &&
                !string.IsNullOrWhiteSpace(node.Property.ServiceId) &&
                !string.IsNullOrWhiteSpace(node.Property.PropertyId) &&
                options.TypeRegistry.TryResolveServicePropertyType(
                    node.Property.ServiceId,
                    node.Property.PropertyId,
                    out var svcPropType,
                    out _))
            {
                return svcPropType;
            }

            if (!string.IsNullOrWhiteSpace(node.Property.TypeHint))
            {
                return AutomationTypeDescriptor.ParseOrUnknown(node.Property.TypeHint);
            }
        }

        // 4. Action node resolved via ServiceDescriptor
        if (string.Equals(node.Kind, GraphNodeKinds.Action, StringComparison.OrdinalIgnoreCase) &&
            node.Service != null &&
            !string.IsNullOrWhiteSpace(node.Service.ServiceId) &&
            !string.IsNullOrWhiteSpace(node.Service.ActionId) &&
            options.TypeRegistry != null &&
            options.TypeRegistry.TryGetService(node.Service.ServiceId, out _))
        {
            // If both ports are null and the source action returns void, treat as sequential control-flow
            if (resolvedSourceType?.Kind == AutomationTypeKind.Void &&
                string.IsNullOrWhiteSpace(targetPort))
            {
                return null;
            }

            if (options.TypeRegistry.TryResolveActionInputType(
                    node.Service.ServiceId,
                    node.Service.ActionId,
                    targetPort,
                    out var actionInType,
                    out var inDiag))
            {
                return actionInType;
            }

            if (inDiag != null && (!string.IsNullOrWhiteSpace(targetPort) || resolvedSourceType != null))
            {
                result.AddDiagnostic(inDiag);
            }
        }

        return null;
    }

    private static void ValidateEdgeSourcePort(
        GraphEdge edge,
        AutomationGraphNode sourceNode,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        // Port semantics are defined per-kind:
        // condition → then | else | (branch labels)
        // loop → body | completed
        // action/property/variableRead/variableWrite → output | value
        // sequence/return/terminate → next | value

        bool portValid = true;
        string kindLower = sourceNode.Kind ?? string.Empty;

        if (string.Equals(kindLower, GraphNodeKinds.Condition, StringComparison.OrdinalIgnoreCase))
        {
            portValid = string.Equals(edge.SourcePort, GraphPortNames.Then, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(edge.SourcePort, GraphPortNames.Else, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(edge.SourcePort, GraphPortNames.Output, StringComparison.OrdinalIgnoreCase);
        }
        else if (string.Equals(kindLower, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase))
        {
            portValid = string.Equals(edge.SourcePort, GraphPortNames.Body, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(edge.SourcePort, GraphPortNames.Completed, StringComparison.OrdinalIgnoreCase);
        }

        if (!portValid)
        {
            result.AddWarning(
                GraphDiagnosticCodes.InvalidEdgePort,
                $"Edge source port '{edge.SourcePort}' on node '{edge.SourceNodeId}' (kind: {sourceNode.Kind}) " +
                $"may not be semantically valid for this node kind.",
                edge.SourceNodeId);
        }
    }

    // -----------------------------------------------------------------
    // Private — cycle detection
    // -----------------------------------------------------------------

    /// <summary>
    /// Detects prohibited structural cycles in the graph.
    /// Cycles through explicit loop-body back-edges are permitted, as they represent the loop iteration.
    /// All other back-edges that form cycles in the non-loop control-flow graph are flagged.
    /// </summary>
    private static void DetectProhibitedCycles(
        AutomationGraphDocument graph,
        Dictionary<string, AutomationGraphNode> nodeMap,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        bool hasEdges = graph.Edges != null && graph.Edges.Count > 0;
        bool hasControlFlow = graph.Nodes != null && graph.Nodes.Any(n => n.ControlFlow != null);
        if (!hasEdges && !hasControlFlow) return;

        // Build the set of loop-sanctioned back-edges:
        // Any edge from a node INSIDE a loop body BACK to a loop node is sanctioned.
        // We identify loop nodes and their declared body node IDs.
        var loopBodyEdges = BuildLoopSanctionedEdgeSet(graph, nodeMap);

        // Build an adjacency list excluding the sanctioned loop back-edges
        var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var nodeId in nodeMap.Keys)
        {
            adjacency[nodeId] = new List<string>();
        }

        // Add edges from control-flow references (thenNodeId, elseNodeId, bodyNodeId, completedNodeId, branches)
        if (graph.Nodes != null)
        {
            foreach (var node in graph.Nodes)
            {
                if (string.IsNullOrWhiteSpace(node.Id)) continue;
                if (node.ControlFlow == null) continue;

                var cf = node.ControlFlow;
                AddEdgeIfValid(adjacency, node.Id, cf.ThenNodeId, nodeMap, loopBodyEdges);
                AddEdgeIfValid(adjacency, node.Id, cf.ElseNodeId, nodeMap, loopBodyEdges);
                AddEdgeIfValid(adjacency, node.Id, cf.CompletedNodeId, nodeMap, loopBodyEdges);

                // Body back-edges from loop body to loop are sanctioned; loop→body edges are forward edges
                if (!string.IsNullOrEmpty(cf.BodyNodeId) && nodeMap.ContainsKey(cf.BodyNodeId))
                {
                    // Only add loop→body as a forward edge if it's not a sanctioned back-edge
                    var key = (node.Id, cf.BodyNodeId);
                    if (!loopBodyEdges.Contains(key))
                    {
                        adjacency[node.Id].Add(cf.BodyNodeId);
                    }
                }

                if (cf.Branches != null)
                {
                    foreach (var branch in cf.Branches)
                    {
                        AddEdgeIfValid(adjacency, node.Id, branch.TargetNodeId, nodeMap, loopBodyEdges);
                    }
                }
            }
        }

        // Add explicit graph edges (excluding sanctioned back-edges)
        if (graph.Edges != null)
        {
            foreach (var edge in graph.Edges)
            {
                if (string.IsNullOrWhiteSpace(edge.SourceNodeId) || string.IsNullOrWhiteSpace(edge.TargetNodeId)) continue;
                if (!nodeMap.ContainsKey(edge.SourceNodeId) || !nodeMap.ContainsKey(edge.TargetNodeId)) continue;

                var key = (edge.SourceNodeId, edge.TargetNodeId);
                if (loopBodyEdges.Contains(key)) continue;

                if (!adjacency.ContainsKey(edge.SourceNodeId))
                    adjacency[edge.SourceNodeId] = new List<string>();

                if (!adjacency[edge.SourceNodeId].Contains(edge.TargetNodeId))
                    adjacency[edge.SourceNodeId].Add(edge.TargetNodeId);
            }
        }

        // DFS-based cycle detection
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var inStack = new HashSet<string>(StringComparer.Ordinal);
        var stackPath = new List<string>();

        foreach (var nodeId in nodeMap.Keys)
        {
            if (visited.Contains(nodeId)) continue;

            if (HasCycleInAdjacency(nodeId, adjacency, visited, inStack, stackPath, out var cyclePath))
            {
                result.AddError(
                    DiagnosticCodes.CircularDependencyDetected,
                    $"Prohibited structural cycle detected in graph: {string.Join(" -> ", cyclePath)}.",
                    nodeId);
                return; // Report first cycle only
            }
        }
    }

    private static HashSet<(string, string)> BuildLoopSanctionedEdgeSet(
        AutomationGraphDocument graph,
        Dictionary<string, AutomationGraphNode> nodeMap)
    {
        // A sanctioned back-edge is: any edge that flows FROM the loop body back TO the loop node.
        // We determine this by finding all loop nodes and collecting their body entry points.
        // The sanctioned reverse edge is (body or any descendant) -> (loop node).
        // For simplicity in v0, we sanction edges where the source IS the bodyNodeId → loopNodeId
        // (direct back-edge only).
        var sanctioned = new HashSet<(string, string)>();

        foreach (var node in graph.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) continue;
            if (!string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase)) continue;
            if (node.ControlFlow?.BodyNodeId == null) continue;

            // The back-edge: body → loop is sanctioned (it is the loop iteration back-edge)
            if (nodeMap.ContainsKey(node.ControlFlow.BodyNodeId))
            {
                sanctioned.Add((node.ControlFlow.BodyNodeId, node.Id));
            }
        }

        return sanctioned;
    }

    private static void AddEdgeIfValid(
        Dictionary<string, List<string>> adjacency,
        string fromId,
        string? toId,
        Dictionary<string, AutomationGraphNode> nodeMap,
        HashSet<(string, string)> sanctioned)
    {
        if (string.IsNullOrEmpty(toId) || !nodeMap.ContainsKey(toId)) return;
        if (sanctioned.Contains((fromId, toId))) return;

        if (!adjacency.ContainsKey(fromId))
            adjacency[fromId] = new List<string>();

        if (!adjacency[fromId].Contains(toId))
            adjacency[fromId].Add(toId);
    }

    private static bool HasCycleInAdjacency(
        string current,
        Dictionary<string, List<string>> adjacency,
        HashSet<string> visited,
        HashSet<string> inStack,
        List<string> stack,
        out List<string> cyclePath)
    {
        cyclePath = new List<string>();
        visited.Add(current);
        inStack.Add(current);
        stack.Add(current);

        if (adjacency.TryGetValue(current, out var neighbors))
        {
            foreach (var neighbor in neighbors)
            {
                if (inStack.Contains(neighbor))
                {
                    int startIndex = stack.IndexOf(neighbor);
                    for (int i = startIndex; i < stack.Count; i++)
                        cyclePath.Add(stack[i]);
                    cyclePath.Add(neighbor);
                    stack.RemoveAt(stack.Count - 1);
                    inStack.Remove(current);
                    return true;
                }

                if (!visited.Contains(neighbor))
                {
                    if (HasCycleInAdjacency(neighbor, adjacency, visited, inStack, stack, out cyclePath))
                    {
                        stack.RemoveAt(stack.Count - 1);
                        inStack.Remove(current);
                        return true;
                    }
                }
            }
        }

        stack.RemoveAt(stack.Count - 1);
        inStack.Remove(current);
        return false;
    }

    // -----------------------------------------------------------------
    // Private — secret value checking in raw JSON
    // -----------------------------------------------------------------

    private static void CheckJsonElementForSecretValues(
        JsonElement root,
        GraphValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var prop in root.EnumerateObject())
        {
            if (DisallowedSecretFieldNames.Contains(prop.Name))
            {
                result.AddError(
                    DiagnosticCodes.SecretValueNotAllowed,
                    $"The graph document must not store secret values or credentials (property '{prop.Name}' found at document root).",
                    options.SourcePath);
            }
        }

        if (root.TryGetProperty("nodes", out var nodesProp) && nodesProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var nodeEl in nodesProp.EnumerateArray())
            {
                if (nodeEl.ValueKind != JsonValueKind.Object) continue;

                string? nodeId = null;
                if (nodeEl.TryGetProperty("id", out var idEl))
                    nodeId = idEl.GetString();

                foreach (var nodeProp in nodeEl.EnumerateObject())
                {
                    if (DisallowedSecretFieldNames.Contains(nodeProp.Name))
                    {
                        result.AddError(
                            DiagnosticCodes.SecretValueNotAllowed,
                            $"Graph node '{nodeId ?? "unknown"}' must not store secret values or credentials " +
                            $"(property '{nodeProp.Name}' found in node).",
                            nodeId ?? options.SourcePath);
                    }
                }
            }
        }
    }
}

