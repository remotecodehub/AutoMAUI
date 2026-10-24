using System.Text.Json;
using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Implements deterministic validation of automation script documents.
/// Validates script identity, node structure, execution dependencies, control-flow consistency,
/// and reference integrity without side effects or code execution.
/// </summary>
public sealed class AutomationScriptValidator : IAutomationScriptValidator
{
    private static readonly Regex IdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_.-]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> DisallowedSecretFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "value", "secretValue", "password", "token", "apiKey", "credential", "secret"
    };

    public PackageValidationResult Validate(
        AutomationScriptDocument script,
        ScriptValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(script);
        options ??= new ScriptValidationOptions();

        var result = new PackageValidationResult();

        // 1. Format version and compatibility
        ValidateFormatVersion(script.FormatVersion, options, result);

        // 2. Script identity
        ValidateScriptIdentity(script, options, result);

        // 3. Script variables
        ValidateScriptVariables(script.Variables, options, result);

        // 4. Secret isolation in metadata
        CheckAdditionalDataForSecretValues(script.AdditionalData, options.SourcePath, result);

        // 5. Nodes collection validation
        if (script.Nodes == null || script.Nodes.Count == 0)
        {
            result.AddError(
                ScriptDiagnosticCodes.MissingScriptNodes,
                "Script document does not contain any nodes. At least one node is required.",
                options.SourcePath);
            return result;
        }

        // 6. Node identity & uniqueness
        var nodeMap = new Dictionary<string, AutomationScriptNode>(StringComparer.Ordinal);
        var seenCaseInsensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in script.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                result.AddError(
                    ScriptDiagnosticCodes.MissingNodeIdentity,
                    "A node in the script is missing its required identifier 'id'.",
                    options.SourcePath);
                continue;
            }

            if (!IdentifierRegex.IsMatch(node.Id))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidNodeIdentity,
                    $"Node identifier '{node.Id}' is invalid. Node identifiers must contain only letters, numbers, underscores, hyphens, and dots.",
                    node.Id);
                continue;
            }

            if (!nodeMap.TryAdd(node.Id, node))
            {
                result.AddError(
                    ScriptDiagnosticCodes.DuplicateNodeIdentity,
                    $"Duplicate node identifier '{node.Id}' found in script document.",
                    node.Id);
            }
            else if (!seenCaseInsensitive.Add(node.Id))
            {
                result.AddError(
                    ScriptDiagnosticCodes.DuplicateNodeIdentity,
                    $"Node identifier '{node.Id}' conflicts with another node differing only in casing.",
                    node.Id);
            }

            CheckAdditionalDataForSecretValues(node.AdditionalData, node.Id, result);
        }

        // 7. Node kinds and properties
        var allowedKinds = options.AllowedNodeKinds ?? ScriptNodeKinds.All;
        foreach (var node in script.Nodes)
        {
            ValidateNode(node, allowedKinds, options, result);
        }

        // 8. Script Entrypoint
        if (!string.IsNullOrEmpty(script.EntrypointNodeId))
        {
            if (!nodeMap.ContainsKey(script.EntrypointNodeId))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidScriptEntrypoint,
                    $"Script specifies entrypointNodeId '{script.EntrypointNodeId}', but no node with this identifier exists in the script.",
                    script.EntrypointNodeId);
            }
        }
        else if (options.RequireEntrypointNode)
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidScriptEntrypoint,
                "Script document is missing the required entrypointNodeId.",
                options.SourcePath);
        }

        // 9. Node References & Execution Ordering
        ValidateNodeReferences(script.Nodes, nodeMap, options, result);

        // 10. Transitions
        if (script.Transitions != null)
        {
            ValidateTransitions(script.Transitions, nodeMap, options, result);
        }

        // 11. Cycle Detection (DAG Dependencies)
        DetectDependencyCycles(script.Nodes, nodeMap, options, result);

        // 12. Linear Next Cycle Detection
        DetectNextCycles(script.Nodes, nodeMap, options, result);

        // 13. Execution Order Consistency
        ValidateExecutionOrderConsistency(script.Nodes, nodeMap, options, result);

        return result;
    }

    public PackageValidationResult Validate(
        string scriptJsonText,
        ScriptValidationOptions? options = null)
    {
        options ??= new ScriptValidationOptions();
        var result = new PackageValidationResult();

        if (string.IsNullOrWhiteSpace(scriptJsonText))
        {
            result.AddError(
                ScriptDiagnosticCodes.EmptyScriptDocument,
                "Script document is empty or whitespace.",
                options.SourcePath);
            return result;
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(scriptJsonText, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidScriptJson,
                $"Script document contains invalid JSON: {ex.Message}",
                options.SourcePath);
            return result;
        }

        using (doc)
        {
            return Validate(doc, options);
        }
    }

    public PackageValidationResult Validate(
        JsonDocument document,
        ScriptValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new ScriptValidationOptions();

        var result = new PackageValidationResult();

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidScriptDocumentShape,
                $"Script document root must be a JSON object, but found {document.RootElement.ValueKind}.",
                options.SourcePath);
            return result;
        }

        // Structural check for forbidden secret values in raw JSON
        CheckJsonElementForSecretValues(document.RootElement, options, result);

        // Deserialize and perform semantic validation
        try
        {
            string rawJson = document.RootElement.GetRawText();
            var script = AutomationScriptSerializer.Deserialize(rawJson);
            var semanticResult = Validate(script, options);
            foreach (var diag in semanticResult.Diagnostics)
            {
                result.AddDiagnostic(diag);
            }
        }
        catch (JsonException ex)
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidScriptJson,
                $"Failed to deserialize automation script: {ex.Message}",
                options.SourcePath);
        }

        return result;
    }

    private static void ValidateFormatVersion(
        string formatVersion,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        if (!options.ValidateFormatVersion) return;

        if (string.IsNullOrWhiteSpace(formatVersion))
        {
            result.AddError(
                ScriptDiagnosticCodes.MissingScriptFormatVersion,
                "Script document is missing required property 'formatVersion'.",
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
            // Map to script diagnostic codes for clear classification
            string code = compat.Diagnostic.Code switch
            {
                DiagnosticCodes.MissingFormatVersion => ScriptDiagnosticCodes.MissingScriptFormatVersion,
                DiagnosticCodes.UnsupportedFormatVersion => ScriptDiagnosticCodes.UnsupportedScriptFormatVersion,
                DiagnosticCodes.InvalidFormatVersion => ScriptDiagnosticCodes.InvalidScriptFormatVersion,
                DiagnosticCodes.UnsupportedOlderFormatVersion => ScriptDiagnosticCodes.UnsupportedScriptFormatVersion,
                DiagnosticCodes.UnsupportedIntermediateFormatVersion => ScriptDiagnosticCodes.UnsupportedScriptFormatVersion,
                _ => compat.Diagnostic.Code
            };

            result.AddError(code, compat.Diagnostic.Message, compat.Diagnostic.Path);
        }
    }

    private static void ValidateScriptIdentity(
        AutomationScriptDocument script,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(script.Id))
        {
            result.AddError(
                ScriptDiagnosticCodes.MissingScriptIdentity,
                "Script document is missing required identifier 'id'.",
                options.SourcePath);
        }
        else if (!IdentifierRegex.IsMatch(script.Id))
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidScriptIdentity,
                $"Script identifier '{script.Id}' is invalid. Identifier must contain only letters, numbers, underscores, hyphens, and dots.",
                script.Id);
        }
    }

    private static void ValidateScriptVariables(
        IReadOnlyList<AutomationVariableDeclaration>? variables,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        if (variables == null || variables.Count == 0) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var v in variables)
        {
            if (string.IsNullOrWhiteSpace(v.Name) || !IdentifierRegex.IsMatch(v.Name))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidScriptVariable,
                    $"Script variable name '{v.Name}' is invalid. Must be a valid identifier.",
                    v.Name);
                continue;
            }

            if (!seen.Add(v.Name))
            {
                result.AddError(
                    ScriptDiagnosticCodes.DuplicateScriptVariable,
                    $"Duplicate script variable declaration '{v.Name}'.",
                    v.Name);
            }

            if (string.IsNullOrWhiteSpace(v.Type) || !options.SupportedVariableTypes.Contains(v.Type))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidScriptVariable,
                    $"Script variable '{v.Name}' declares unsupported type '{v.Type}'.",
                    v.Name);
            }
        }
    }

    private static void ValidateNode(
        AutomationScriptNode node,
        IReadOnlySet<string> allowedKinds,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(node.Kind))
        {
            result.AddError(
                ScriptDiagnosticCodes.MissingNodeKind,
                $"Node '{node.Id}' is missing required property 'kind'.",
                node.Id);
            return;
        }

        if (!options.AllowCustomNodeKinds && !allowedKinds.Contains(node.Kind))
        {
            result.AddError(
                ScriptDiagnosticCodes.InvalidNodeKind,
                $"Node '{node.Id}' specifies unsupported kind '{node.Kind}'. Supported kinds: {string.Join(", ", allowedKinds)}.",
                node.Id);
        }

        // Action node validation
        if (string.Equals(node.Kind, ScriptNodeKinds.Action, StringComparison.OrdinalIgnoreCase))
        {
            if (node.Service == null)
            {
                result.AddError(
                    ScriptDiagnosticCodes.InvalidServiceReference,
                    $"Action node '{node.Id}' must specify a 'service' reference.",
                    node.Id);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(node.Service.ServiceId))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.InvalidServiceReference,
                        $"Action node '{node.Id}' service reference must specify a non-empty 'serviceId'.",
                        node.Id);
                }
                if (string.IsNullOrWhiteSpace(node.Service.ActionId))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.InvalidServiceReference,
                        $"Action node '{node.Id}' service reference must specify a non-empty 'actionId'.",
                        node.Id);
                }
                if (options.ServiceExists != null &&
                    !string.IsNullOrWhiteSpace(node.Service.ServiceId) &&
                    !options.ServiceExists(node.Service.ServiceId))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.InvalidServiceReference,
                        $"Action node '{node.Id}' references service '{node.Service.ServiceId}' which is not declared or available in the package.",
                        node.Service.ServiceId);
                }
            }
        }

        // Condition node validation
        if (string.Equals(node.Kind, ScriptNodeKinds.Condition, StringComparison.OrdinalIgnoreCase))
        {
            if (node.ControlFlow == null || string.IsNullOrWhiteSpace(node.ControlFlow.Condition))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InconsistentControlFlow,
                    $"Condition node '{node.Id}' must declare a 'condition' in its controlFlow configuration.",
                    node.Id);
            }

            if (node.ControlFlow != null)
            {
                bool hasTarget = !string.IsNullOrWhiteSpace(node.ControlFlow.ThenNodeId) ||
                                 !string.IsNullOrWhiteSpace(node.ControlFlow.ElseNodeId) ||
                                 (node.ControlFlow.Branches != null && node.ControlFlow.Branches.Count > 0);

                if (!hasTarget)
                {
                    result.AddError(
                        ScriptDiagnosticCodes.InconsistentControlFlow,
                        $"Condition node '{node.Id}' must specify at least one target branch ('thenNodeId', 'elseNodeId', or 'branches').",
                        node.Id);
                }
            }
        }

        // Loop node validation
        if (string.Equals(node.Kind, ScriptNodeKinds.Loop, StringComparison.OrdinalIgnoreCase))
        {
            if (node.ControlFlow == null || string.IsNullOrWhiteSpace(node.ControlFlow.BodyNodeId))
            {
                result.AddError(
                    ScriptDiagnosticCodes.InconsistentControlFlow,
                    $"Loop node '{node.Id}' must specify a 'bodyNodeId' in its controlFlow configuration.",
                    node.Id);
            }

            if (node.ControlFlow != null && !string.IsNullOrWhiteSpace(node.ControlFlow.LoopKind))
            {
                if (!string.Equals(node.ControlFlow.LoopKind, "forEach", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(node.ControlFlow.LoopKind, "while", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(node.ControlFlow.LoopKind, "repeat", StringComparison.OrdinalIgnoreCase))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.InconsistentControlFlow,
                        $"Loop node '{node.Id}' specifies unsupported loopKind '{node.ControlFlow.LoopKind}'. Supported: forEach, while, repeat.",
                        node.Id);
                }
            }
        }
    }

    private static void ValidateNodeReferences(
        IReadOnlyList<AutomationScriptNode> nodes,
        Dictionary<string, AutomationScriptNode> nodeMap,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var node in nodes)
        {
            // 1. Next link
            if (!string.IsNullOrEmpty(node.Next))
            {
                if (string.Equals(node.Next, node.Id, StringComparison.Ordinal))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.SelfReferencingNode,
                        $"Node '{node.Id}' cannot specify itself as 'next'.",
                        node.Id);
                }
                else if (!nodeMap.ContainsKey(node.Next))
                {
                    result.AddError(
                        ScriptDiagnosticCodes.NodeReferenceNotFound,
                        $"Node '{node.Id}' references non-existent next node '{node.Next}'.",
                        node.Id);
                }
            }

            // 2. DependsOn list
            if (node.DependsOn != null)
            {
                foreach (var dep in node.DependsOn)
                {
                    if (string.Equals(dep, node.Id, StringComparison.Ordinal))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.SelfReferencingNode,
                            $"Node '{node.Id}' cannot declare a dependency on itself.",
                            node.Id);
                    }
                    else if (!nodeMap.ContainsKey(dep))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.NodeReferenceNotFound,
                            $"Node '{node.Id}' depends on non-existent node '{dep}'.",
                            node.Id);
                    }
                }
            }

            // 3. ControlFlow targets
            if (node.ControlFlow != null)
            {
                var cf = node.ControlFlow;

                if (!string.IsNullOrEmpty(cf.ThenNodeId))
                {
                    if (string.Equals(cf.ThenNodeId, node.Id, StringComparison.Ordinal))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.SelfReferencingNode,
                            $"Node '{node.Id}' cannot specify itself as thenNodeId.",
                            node.Id);
                    }
                    else if (!nodeMap.ContainsKey(cf.ThenNodeId))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.NodeReferenceNotFound,
                            $"Node '{node.Id}' references non-existent thenNodeId '{cf.ThenNodeId}'.",
                            node.Id);
                    }
                }

                if (!string.IsNullOrEmpty(cf.ElseNodeId))
                {
                    if (string.Equals(cf.ElseNodeId, node.Id, StringComparison.Ordinal))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.SelfReferencingNode,
                            $"Node '{node.Id}' cannot specify itself as elseNodeId.",
                            node.Id);
                    }
                    else if (!nodeMap.ContainsKey(cf.ElseNodeId))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.NodeReferenceNotFound,
                            $"Node '{node.Id}' references non-existent elseNodeId '{cf.ElseNodeId}'.",
                            node.Id);
                    }
                }

                if (!string.IsNullOrEmpty(cf.BodyNodeId))
                {
                    if (!nodeMap.ContainsKey(cf.BodyNodeId))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.NodeReferenceNotFound,
                            $"Loop node '{node.Id}' references non-existent bodyNodeId '{cf.BodyNodeId}'.",
                            node.Id);
                    }
                }

                if (!string.IsNullOrEmpty(cf.CompletedNodeId))
                {
                    if (string.Equals(cf.CompletedNodeId, node.Id, StringComparison.Ordinal))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.SelfReferencingNode,
                            $"Loop node '{node.Id}' cannot specify itself as completedNodeId.",
                            node.Id);
                    }
                    else if (!nodeMap.ContainsKey(cf.CompletedNodeId))
                    {
                        result.AddError(
                            ScriptDiagnosticCodes.NodeReferenceNotFound,
                            $"Loop node '{node.Id}' references non-existent completedNodeId '{cf.CompletedNodeId}'.",
                            node.Id);
                    }
                }

                if (cf.Branches != null)
                {
                    foreach (var branch in cf.Branches)
                    {
                        if (string.Equals(branch.TargetNodeId, node.Id, StringComparison.Ordinal))
                        {
                            result.AddError(
                                ScriptDiagnosticCodes.SelfReferencingNode,
                                $"Branch in node '{node.Id}' cannot specify itself as targetNodeId.",
                                node.Id);
                        }
                        else if (!string.IsNullOrEmpty(branch.TargetNodeId) && !nodeMap.ContainsKey(branch.TargetNodeId))
                        {
                            result.AddError(
                                ScriptDiagnosticCodes.NodeReferenceNotFound,
                                $"Branch in node '{node.Id}' references non-existent target node '{branch.TargetNodeId}'.",
                                node.Id);
                        }
                    }
                }
            }

            // 4. Parameter node output references
            if (node.Parameters != null)
            {
                foreach (var (paramName, paramVal) in node.Parameters)
                {
                    if (paramVal.IsNodeOutputReference)
                    {
                        if (string.Equals(paramVal.NodeId, node.Id, StringComparison.Ordinal))
                        {
                            result.AddError(
                                ScriptDiagnosticCodes.SelfReferencingNode,
                                $"Parameter '{paramName}' in node '{node.Id}' cannot reference its own node output.",
                                node.Id);
                        }
                        else if (!string.IsNullOrEmpty(paramVal.NodeId) && !nodeMap.ContainsKey(paramVal.NodeId))
                        {
                            result.AddError(
                                ScriptDiagnosticCodes.NodeReferenceNotFound,
                                $"Parameter '{paramName}' in node '{node.Id}' references non-existent upstream node '{paramVal.NodeId}'.",
                                node.Id);
                        }
                    }
                }
            }
        }
    }

    private static void ValidateTransitions(
        IReadOnlyList<ScriptTransition> transitions,
        Dictionary<string, AutomationScriptNode> nodeMap,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var trans in transitions)
        {
            if (string.IsNullOrWhiteSpace(trans.FromNodeId) || !nodeMap.ContainsKey(trans.FromNodeId))
            {
                result.AddError(
                    ScriptDiagnosticCodes.NodeReferenceNotFound,
                    $"Transition references non-existent source node '{trans.FromNodeId}'.",
                    trans.FromNodeId);
            }

            if (string.IsNullOrWhiteSpace(trans.ToNodeId) || !nodeMap.ContainsKey(trans.ToNodeId))
            {
                result.AddError(
                    ScriptDiagnosticCodes.NodeReferenceNotFound,
                    $"Transition references non-existent target node '{trans.ToNodeId}'.",
                    trans.ToNodeId);
            }

            if (!string.IsNullOrEmpty(trans.FromNodeId) && string.Equals(trans.FromNodeId, trans.ToNodeId, StringComparison.Ordinal))
            {
                result.AddError(
                    ScriptDiagnosticCodes.SelfReferencingNode,
                    $"Transition cannot connect node '{trans.FromNodeId}' directly to itself.",
                    trans.FromNodeId);
            }
        }
    }

    private static void DetectDependencyCycles(
        IReadOnlyList<AutomationScriptNode> nodes,
        Dictionary<string, AutomationScriptNode> nodeMap,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var inStack = new HashSet<string>(StringComparer.Ordinal);
        var stack = new List<string>();

        foreach (var node in nodes)
        {
            if (visited.Contains(node.Id)) continue;
            if (HasCycle(node.Id, nodeMap, visited, inStack, stack, out var cyclePath))
            {
                result.AddError(
                    ScriptDiagnosticCodes.CircularDependencyDetected,
                    $"Circular execution dependency detected: {string.Join(" -> ", cyclePath)}.",
                    node.Id);
                return;
            }
        }
    }

    private static bool HasCycle(
        string currentId,
        Dictionary<string, AutomationScriptNode> nodeMap,
        HashSet<string> visited,
        HashSet<string> inStack,
        List<string> stack,
        out List<string> cyclePath)
    {
        cyclePath = new List<string>();
        visited.Add(currentId);
        inStack.Add(currentId);
        stack.Add(currentId);

        if (nodeMap.TryGetValue(currentId, out var node) && node.DependsOn != null)
        {
            foreach (var dep in node.DependsOn)
            {
                if (!nodeMap.ContainsKey(dep)) continue;

                if (inStack.Contains(dep))
                {
                    int startIndex = stack.IndexOf(dep);
                    for (int i = startIndex; i < stack.Count; i++)
                    {
                        cyclePath.Add(stack[i]);
                    }
                    cyclePath.Add(dep);
                    return true;
                }

                if (!visited.Contains(dep))
                {
                    if (HasCycle(dep, nodeMap, visited, inStack, stack, out cyclePath))
                    {
                        return true;
                    }
                }
            }
        }

        stack.RemoveAt(stack.Count - 1);
        inStack.Remove(currentId);
        return false;
    }

    private static void DetectNextCycles(
        IReadOnlyList<AutomationScriptNode> nodes,
        Dictionary<string, AutomationScriptNode> nodeMap,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            if (string.IsNullOrEmpty(node.Next)) continue;

            var path = new List<string>();
            var inPath = new HashSet<string>(StringComparer.Ordinal);
            string? current = node.Id;

            while (!string.IsNullOrEmpty(current) && nodeMap.TryGetValue(current, out var currNode))
            {
                if (inPath.Contains(current))
                {
                    int start = path.IndexOf(current);
                    var cycle = path.Skip(start).Append(current).ToList();
                    result.AddError(
                        ScriptDiagnosticCodes.CircularDependencyDetected,
                        $"Circular execution chain detected in 'next' sequence: {string.Join(" -> ", cycle)}.",
                        node.Id);
                    return;
                }

                if (!visited.Add(current))
                {
                    break;
                }

                inPath.Add(current);
                path.Add(current);
                current = currNode.Next;
            }
        }
    }

    private static void ValidateExecutionOrderConsistency(
        IReadOnlyList<AutomationScriptNode> nodes,
        Dictionary<string, AutomationScriptNode> nodeMap,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var node in nodes)
        {
            if (!node.Order.HasValue) continue;

            if (node.DependsOn != null)
            {
                foreach (var depId in node.DependsOn)
                {
                    if (nodeMap.TryGetValue(depId, out var depNode) && depNode.Order.HasValue)
                    {
                        if (depNode.Order.Value >= node.Order.Value)
                        {
                            result.AddError(
                                ScriptDiagnosticCodes.InvalidExecutionOrder,
                                $"Node '{node.Id}' has order {node.Order.Value} but depends on node '{depId}' which has equal or higher order {depNode.Order.Value}.",
                                node.Id);
                        }
                    }
                }
            }
        }
    }

    private static void CheckJsonElementForSecretValues(
        JsonElement root,
        ScriptValidationOptions options,
        PackageValidationResult result)
    {
        foreach (var prop in root.EnumerateObject())
        {
            if (DisallowedSecretFieldNames.Contains(prop.Name))
            {
                result.AddError(
                    DiagnosticCodes.SecretValueNotAllowed,
                    $"The script must not store secret values or credentials (property '{prop.Name}' found at script root).",
                    options.SourcePath);
            }
        }

        if (root.TryGetProperty("nodes", out var nodesProp) && nodesProp.ValueKind == JsonValueKind.Array)
        {
            foreach (var nodeEl in nodesProp.EnumerateArray())
            {
                if (nodeEl.ValueKind == JsonValueKind.Object)
                {
                    string nodeId = nodeEl.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                    foreach (var prop in nodeEl.EnumerateObject())
                    {
                        if (DisallowedSecretFieldNames.Contains(prop.Name))
                        {
                            result.AddError(
                                DiagnosticCodes.SecretValueNotAllowed,
                                $"Node '{nodeId}' must not store secret values or credentials (property '{prop.Name}' found).",
                                nodeId);
                        }
                    }
                }
            }
        }
    }

    private static void CheckAdditionalDataForSecretValues(
        IDictionary<string, object?>? additionalData,
        string target,
        PackageValidationResult result)
    {
        if (additionalData == null) return;

        foreach (var (key, _) in additionalData)
        {
            if (DisallowedSecretFieldNames.Contains(key))
            {
                result.AddError(
                    DiagnosticCodes.SecretValueNotAllowed,
                    $"The script must not store secret values or credentials (found '{key}' in metadata).",
                    target);
            }
        }
    }
}
