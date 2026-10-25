using System.Globalization;
using AutoCore;
using AutoPackages.Abstractions.Context;

namespace AutoSerialization;

/// <summary>
/// Represents a single runtime variable entry within a scope frame of <see cref="AutomationVariableStore"/>.
/// </summary>
public sealed class VariableRuntimeEntry
{
    public required string Name { get; init; }
    public required AutomationTypeDescriptor Type { get; init; }
    public required string RawDeclaredType { get; init; }
    public required VariableScope Scope { get; init; }
    public required VariableLifetime Lifetime { get; init; }
    public required bool IsReadOnly { get; init; }
    public required bool IsRequired { get; init; }
    public object? Value { get; internal set; }
    public bool IsInitialized { get; internal set; }
}

/// <summary>
/// Hierarchical, type-safe runtime store for automation variables, environment configuration bindings,
/// expression evaluation context, and node output propagation (Issue #4).
/// Implements both <see cref="IServiceVariables"/> and <see cref="IExpressionEvaluationContext"/>.
/// </summary>
public sealed class AutomationVariableStore : IServiceVariables, IExpressionEvaluationContext
{
    private readonly Dictionary<string, VariableRuntimeEntry> _environmentScope = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, VariableRuntimeEntry> _packageScope = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, VariableRuntimeEntry>? _workflowScope;
    private readonly List<Dictionary<string, VariableRuntimeEntry>> _localScopes = [];
    private readonly HashSet<string> _exitedScopeVariableNames = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<(string NodeId, string OutputName), (object? Value, AutomationTypeDescriptor Type)> _nodeOutputs =
        new(NodeOutputKeyComparer.Instance);
    private readonly Dictionary<(string ServiceId, string PropertyId), object?> _serviceProperties =
        new(NodeOutputKeyComparer.Instance);

    /// <summary>
    /// Gets whether a workflow scope is currently active.
    /// </summary>
    public bool HasActiveWorkflowScope => _workflowScope is not null;

    /// <summary>
    /// Gets the current number of active local/block scopes on the stack.
    /// </summary>
    public int ActiveLocalScopeDepth => _localScopes.Count;

    // -----------------------------------------------------------------
    // Initialization — Environment, Package, Workflow, Local
    // -----------------------------------------------------------------

    /// <summary>
    /// Resolves and initializes environment variable declarations into the read-only <see cref="VariableScope.Environment"/> scope.
    /// </summary>
    public PackageValidationResult InitializeEnvironment(
        IEnumerable<AutomationEnvironmentVariableDeclaration>? declarations,
        IEnvironmentVariableProvider? provider = null)
    {
        var result = new PackageValidationResult();
        if (declarations is null)
        {
            return result;
        }

        provider ??= NullEnvironmentVariableProvider.Instance;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var decl in declarations)
        {
            if (decl is null)
            {
                continue;
            }

            if (!VariableTypeHelper.IsValidIdentifier(decl.Name))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Environment variable declaration '{decl.Name}' has an invalid identifier.",
                    decl.Name);
                continue;
            }

            if (!seen.Add(decl.Name))
            {
                result.AddError(
                    VariableDiagnosticCodes.DuplicateVariableInScope,
                    $"Duplicate environment variable declaration '{decl.Name}'.",
                    decl.Name);
                continue;
            }

            if (!decl.TryResolveTypeDescriptor(out var targetType))
            {
                result.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"Environment variable '{decl.Name}' declares an unsupported type '{decl.Type}'.",
                    decl.Name);
                continue;
            }

            bool foundInProvider = provider.TryGetEnvironmentVariable(decl.Name, out string? rawValue);
            string? effectiveRaw = foundInProvider ? rawValue : decl.DefaultValue;

            if (!EnvironmentValueConverter.TryConvertStringValue(
                    decl.Name,
                    effectiveRaw,
                    targetType,
                    out object? converted,
                    out var convDiag,
                    isRequired: decl.Required && decl.DefaultValue is null,
                    rawDeclaredType: decl.Type,
                    targetPath: $"environment.{decl.Name}"))
            {
                if (convDiag is not null)
                {
                    result.AddDiagnostic(convDiag);
                }
                continue;
            }

            _environmentScope[decl.Name] = new VariableRuntimeEntry
            {
                Name = decl.Name,
                Type = targetType,
                RawDeclaredType = decl.Type ?? "string",
                Scope = VariableScope.Environment,
                Lifetime = VariableLifetime.Run,
                IsReadOnly = true,
                IsRequired = decl.Required,
                Value = converted,
                IsInitialized = true
            };
        }

        return result;
    }

    /// <summary>
    /// Validates and initializes variable declarations in the specified <paramref name="targetScope"/>.
    /// Supports literal default values, environment variable bindings, initial expressions, and explicit runtime overrides.
    /// </summary>
    public PackageValidationResult InitializeVariables(
        IEnumerable<AutomationVariableDeclaration>? declarations,
        VariableScope targetScope = VariableScope.Package,
        IEnvironmentVariableProvider? environmentProvider = null,
        IReadOnlyDictionary<string, object?>? initialOverrides = null)
    {
        var result = new PackageValidationResult();
        if (declarations is null)
        {
            return result;
        }

        if (targetScope == VariableScope.Environment)
        {
            result.AddError(
                VariableDiagnosticCodes.InvalidVariableScope,
                "Variables cannot be initialized directly into the 'environment' scope; use InitializeEnvironment instead.",
                "variables");
            return result;
        }

        environmentProvider ??= NullEnvironmentVariableProvider.Instance;
        var scopeDict = GetOrCreateScopeDictionary(targetScope);
        var declList = declarations.Where(d => d is not null).ToList();
        var seenInBatch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validDeclarations = new List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)>();

        foreach (var decl in declList)
        {
            string targetPath = $"{VariableScopes.ToCanonicalString(targetScope)}.{decl.Name}";

            if (!VariableTypeHelper.IsValidIdentifier(decl.Name))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Variable declaration '{decl.Name}' has an invalid identifier.",
                    targetPath);
                continue;
            }

            if (!seenInBatch.Add(decl.Name) || scopeDict.ContainsKey(decl.Name))
            {
                result.AddError(
                    VariableDiagnosticCodes.DuplicateVariableInScope,
                    $"Duplicate variable declaration '{decl.Name}' in scope '{VariableScopes.ToCanonicalString(targetScope)}'.",
                    targetPath);
                continue;
            }

            if (!decl.TryResolveScope(targetScope, out var resolvedScope) ||
                !VariableScopes.IsScopeValidForContainer(resolvedScope, targetScope))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableScope,
                    $"Variable '{decl.Name}' declares invalid scope '{decl.Scope}' for container scope '{VariableScopes.ToCanonicalString(targetScope)}'.",
                    targetPath);
                continue;
            }

            // Check if shadowing a read-only outer variable in Package scope
            if (resolvedScope != VariableScope.Package &&
                _packageScope.TryGetValue(decl.Name, out var outerPkgVar) &&
                outerPkgVar.IsReadOnly)
            {
                result.AddError(
                    VariableDiagnosticCodes.ConflictingVariableDeclaration,
                    $"Variable '{decl.Name}' in scope '{VariableScopes.ToCanonicalString(resolvedScope)}' cannot shadow read-only package variable '{outerPkgVar.Name}'.",
                    targetPath);
                continue;
            }

            if (!decl.TryResolveTypeDescriptor(out var varType))
            {
                result.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"Variable '{decl.Name}' declares an unknown or unsupported type '{decl.Type}'.",
                    targetPath);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(decl.EnvironmentVariable) &&
                !string.IsNullOrWhiteSpace(decl.InitialExpression))
            {
                result.AddError(
                    VariableDiagnosticCodes.ConflictingVariableDeclaration,
                    $"Variable '{decl.Name}' cannot specify both 'environmentVariable' and 'initialExpression'.",
                    targetPath);
                continue;
            }

            validDeclarations.Add((decl, varType, resolvedScope));
        }

        // Detect circular dependencies across InitialExpressions in this batch
        var orderedDeclarations = OrderByExpressionDependencies(validDeclarations, result);

        foreach (var (decl, varType, resolvedScope) in orderedDeclarations)
        {
            string targetPath = $"{VariableScopes.ToCanonicalString(resolvedScope)}.{decl.Name}";
            var targetDict = GetOrCreateScopeDictionary(resolvedScope);

            if (!TryComputeInitialValue(
                    decl,
                    varType,
                    environmentProvider,
                    initialOverrides,
                    targetPath,
                    result,
                    out object? initialValue))
            {
                continue;
            }

            _exitedScopeVariableNames.Remove(decl.Name);
            targetDict[decl.Name] = new VariableRuntimeEntry
            {
                Name = decl.Name,
                Type = varType,
                RawDeclaredType = decl.Type,
                Scope = resolvedScope,
                Lifetime = VariableScopes.GetLifetime(resolvedScope),
                IsReadOnly = decl.ReadOnly,
                IsRequired = decl.Required,
                Value = initialValue,
                IsInitialized = true
            };
        }

        return result;
    }

    /// <summary>
    /// Enters a new <see cref="VariableScope.Workflow"/> scope, initializing any workflow-scoped variables.
    /// Disposing the returned token exits the workflow scope and makes its variables unavailable.
    /// </summary>
    public IDisposable BeginWorkflowScope(
        IEnumerable<AutomationVariableDeclaration>? workflowVariables,
         out PackageValidationResult diagnostics,
        IEnvironmentVariableProvider? environmentProvider = null,
        IReadOnlyDictionary<string, object?>? initialOverrides = null)
    {
        _workflowScope = new Dictionary<string, VariableRuntimeEntry>(StringComparer.OrdinalIgnoreCase);
        diagnostics = InitializeVariables(workflowVariables, VariableScope.Workflow, environmentProvider, initialOverrides);
        return new ScopeLease(EndWorkflowScope);
    }

    /// <summary>
    /// Exits the active <see cref="VariableScope.Workflow"/> scope and any nested <see cref="VariableScope.Local"/> scopes.
    /// Variables declared in those scopes cease to be available.
    /// </summary>
    public void EndWorkflowScope()
    {
        while (_localScopes.Count > 0)
        {
            EndLocalScope();
        }

        if (_workflowScope is not null)
        {
            foreach (var name in _workflowScope.Keys)
            {
                if (!IsDeclaredInActiveScopes(name, excludeWorkflow: true))
                {
                    _exitedScopeVariableNames.Add(name);
                }
            }
            _workflowScope = null;
        }
    }

    /// <summary>
    /// Enters a new <see cref="VariableScope.Local"/> block scope.
    /// Disposing the returned token pops the local scope and marks its variables as out-of-scope.
    /// </summary>
    public IDisposable BeginLocalScope(
        IEnumerable<AutomationVariableDeclaration>? localVariables,
        out PackageValidationResult diagnostics,
        IEnvironmentVariableProvider? environmentProvider = null,
        IReadOnlyDictionary<string, object?>? initialOverrides = null)
    {
        _localScopes.Add(new Dictionary<string, VariableRuntimeEntry>(StringComparer.OrdinalIgnoreCase));
        diagnostics = InitializeVariables(localVariables, VariableScope.Local, environmentProvider, initialOverrides);
        return new ScopeLease(EndLocalScope);
    }

    /// <summary>
    /// Exits the innermost active <see cref="VariableScope.Local"/> block scope.
    /// </summary>
    public void EndLocalScope()
    {
        if (_localScopes.Count == 0)
        {
            return;
        }

        var popped = _localScopes[^1];
        _localScopes.RemoveAt(_localScopes.Count - 1);

        foreach (var name in popped.Keys)
        {
            if (!IsDeclaredInActiveScopes(name))
            {
                _exitedScopeVariableNames.Add(name);
            }
        }
    }

    /// <summary>
    /// Begins a local loop iteration scope for <paramref name="itemVariableName"/> and optional <paramref name="indexVariableName"/>.
    /// When disposed, the iteration variables cease to be available.
    /// </summary>
    public LoopIterationScope BeginLoopIterationScope(
        string? itemVariableName,
        AutomationTypeDescriptor itemType,
        object? initialItemValue,
        out PackageValidationResult diagnostics,
        string? indexVariableName = null,
        int initialIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(itemType);
        diagnostics = new PackageValidationResult();
        var frame = new Dictionary<string, VariableRuntimeEntry>(StringComparer.OrdinalIgnoreCase);
        _localScopes.Add(frame);

        if (!string.IsNullOrWhiteSpace(itemVariableName))
        {
            if (!VariableTypeHelper.IsValidIdentifier(itemVariableName))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Loop itemVariable '{itemVariableName}' is not a valid variable identifier.",
                    itemVariableName);
            }
            else if (!VariableTypeHelper.TryValidateAndNormalizeValue(initialItemValue, itemType, out var normItem, out var err))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Loop itemVariable '{itemVariableName}' initial value is incompatible with '{itemType.ToCanonicalString()}': {err}",
                    itemVariableName);
            }
            else
            {
                _exitedScopeVariableNames.Remove(itemVariableName);
                frame[itemVariableName] = new VariableRuntimeEntry
                {
                    Name = itemVariableName,
                    Type = itemType,
                    RawDeclaredType = itemType.ToCanonicalString(),
                    Scope = VariableScope.Local,
                    Lifetime = VariableLifetime.Block,
                    IsReadOnly = true,
                    IsRequired = true,
                    Value = normItem,
                    IsInitialized = true
                };
            }
        }

        if (!string.IsNullOrWhiteSpace(indexVariableName))
        {
            if (!VariableTypeHelper.IsValidIdentifier(indexVariableName))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Loop indexVariable '{indexVariableName}' is not a valid variable identifier.",
                    indexVariableName);
            }
            else if (frame.ContainsKey(indexVariableName))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.DuplicateVariableInScope,
                    $"Loop indexVariable '{indexVariableName}' collides with itemVariable of the same name.",
                    indexVariableName);
            }
            else
            {
                _exitedScopeVariableNames.Remove(indexVariableName);
                frame[indexVariableName] = new VariableRuntimeEntry
                {
                    Name = indexVariableName,
                    Type = AutomationTypeDescriptor.Integer,
                    RawDeclaredType = "int",
                    Scope = VariableScope.Local,
                    Lifetime = VariableLifetime.Block,
                    IsReadOnly = true,
                    IsRequired = true,
                    Value = initialIndex,
                    IsInitialized = true
                };
            }
        }

        return new LoopIterationScope(this, frame, itemVariableName, itemType, indexVariableName);
    }

    // -----------------------------------------------------------------
    // Resolution, Assignment, and Propagation
    // -----------------------------------------------------------------

    /// <summary>
    /// Resolves a variable entry according to scope precedence:
    /// <c>Local</c> (innermost to outermost) -> <c>Workflow</c> -> <c>Package</c> -> <c>Environment</c>.
    /// </summary>
    public bool TryResolveVariableEntry(
        string name,
        out VariableRuntimeEntry? entry,
        out PackageDiagnostic? diagnostic,
        VariableScope? explicitScope = null)
    {
        entry = null;
        diagnostic = null;

        if (!VariableTypeHelper.IsValidIdentifier(name))
        {
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.InvalidVariableIdentifier,
                $"Variable reference '{name}' is not a valid identifier.",
                DiagnosticSeverity.Error,
                name);
            return false;
        }

        if (explicitScope.HasValue)
        {
            return TryResolveInExplicitScope(name, explicitScope.Value, out entry, out diagnostic);
        }

        // 1. Innermost Local scope -> outermost Local scope
        for (int i = _localScopes.Count - 1; i >= 0; i--)
        {
            if (_localScopes[i].TryGetValue(name, out entry))
            {
                return true;
            }
        }

        // 2. Workflow scope
        if (_workflowScope is not null && _workflowScope.TryGetValue(name, out entry))
        {
            return true;
        }

        // 3. Package scope
        if (_packageScope.TryGetValue(name, out entry))
        {
            return true;
        }

        // 4. Environment scope
        if (_environmentScope.TryGetValue(name, out entry))
        {
            return true;
        }

        if (_exitedScopeVariableNames.Contains(name))
        {
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.InaccessibleVariableScope,
                $"Variable '{name}' is no longer accessible because its lexical or workflow scope has ended.",
                DiagnosticSeverity.Error,
                name);
            return false;
        }

        diagnostic = new PackageDiagnostic(
            VariableDiagnosticCodes.UnresolvedVariableReference,
            $"Variable '{name}' is not declared in any visible scope.",
            DiagnosticSeverity.Error,
            name);
        return false;
    }

    /// <summary>
    /// Attempts to read a variable's value with structured diagnostics for unresolved or out-of-scope references.
    /// </summary>
    public bool TryGetValue(
        string name,
        out object? value,
        out PackageDiagnostic? diagnostic,
        VariableScope? explicitScope = null)
    {
        value = null;
        if (!TryResolveVariableEntry(name, out var entry, out diagnostic, explicitScope) || entry is null)
        {
            return false;
        }

        value = entry.Value;
        return true;
    }

    /// <summary>
    /// Assigns a new value to an existing mutable variable, validating existence, scope accessibility,
    /// mutability (<c>readOnly</c> / <c>environment</c>), and type/nullability compatibility.
    /// </summary>
    public bool TryAssign(
        string name,
        object? value,
        out PackageDiagnostic? diagnostic,
        AutomationTypeDescriptor? sourceType = null,
        VariableScope? explicitScope = null)
    {
        diagnostic = null;

        if (!TryResolveVariableEntry(name, out var entry, out diagnostic, explicitScope) || entry is null)
        {
            return false;
        }

        if (entry.Scope == VariableScope.Environment || entry.IsReadOnly)
        {
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                $"Cannot assign to variable '{entry.Name}' in scope '{VariableScopes.ToCanonicalString(entry.Scope)}' because it is read-only.",
                DiagnosticSeverity.Error,
                entry.Name);
            return false;
        }

        if (sourceType is not null)
        {
            var compat = AutomationTypeCompatibility.Evaluate(sourceType, entry.Type);
            if (!compat.IsAssignable)
            {
                diagnostic = new PackageDiagnostic(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Cannot assign value of type '{sourceType.ToCanonicalString()}' to variable '{entry.Name}' of type '{entry.Type.ToCanonicalString()}': {compat.Message}",
                    DiagnosticSeverity.Error,
                    entry.Name);
                return false;
            }
        }

        if (!VariableTypeHelper.TryValidateAndNormalizeValue(
                value,
                entry.Type,
                out var normalizedValue,
                out var errorReason,
                entry.RawDeclaredType))
        {
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.IncompatibleVariableAssignment,
                $"Cannot assign incompatible value to variable '{entry.Name}' of type '{entry.Type.ToCanonicalString()}': {errorReason}",
                DiagnosticSeverity.Error,
                entry.Name);
            return false;
        }

        entry.Value = normalizedValue;
        entry.IsInitialized = true;
        return true;
    }

    /// <summary>
    /// Evaluates a canonical expression using <see cref="ExpressionEvaluator"/> (Issue #11) and assigns
    /// the resulting value to <paramref name="targetVariableName"/>.
    /// </summary>
    public bool PropagateExpressionToVariable(
        string targetVariableName,
        string expressionText,
        out object? evaluatedValue,
        out PackageValidationResult diagnostics,
        VariableScope? explicitScope = null)
    {
        evaluatedValue = null;
        diagnostics = new PackageValidationResult();

        if (!TryResolveVariableEntry(targetVariableName, out var entry, out var resolveDiag, explicitScope) || entry is null)
        {
            if (resolveDiag is not null)
            {
                diagnostics.AddDiagnostic(resolveDiag);
            }
            return false;
        }

        if (entry.Scope == VariableScope.Environment || entry.IsReadOnly)
        {
            diagnostics.AddError(
                VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                $"Cannot propagate expression result to variable '{entry.Name}' because it is read-only.",
                targetVariableName);
            return false;
        }

        // Static type-check first against active variables/outputs
        var registry = BuildTypeRegistry();
        var typeCheck = ExpressionTypeChecker.Validate(
            expressionText,
            new ExpressionValidationOptions
            {
                TypeRegistry = registry,
                ExpectedResultType = entry.Type,
                RequireDeclaredVariables = true,
                TargetPath = targetVariableName
            });

        if (!typeCheck.IsValid)
        {
            foreach (var d in typeCheck.Diagnostics)
            {
                diagnostics.AddDiagnostic(d);
            }

            if (typeCheck.Diagnostics.Any(d =>
                    d.Code is TypeDiagnosticCodes.IncompatibleType
                        or TypeDiagnosticCodes.IncompatibleNullability
                        or TypeDiagnosticCodes.IncompatibleCollectionType
                        or TypeDiagnosticCodes.IncompatibleCustomType
                        or ExpressionDiagnosticCodes.UnsupportedExpressionConversion
                        or ExpressionDiagnosticCodes.IncompatibleExpressionNullability))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Expression result type '{typeCheck.InferredType?.ToCanonicalString()}' is incompatible with variable '{entry.Name}' of type '{entry.Type.ToCanonicalString()}'.",
                    targetVariableName);
            }

            return false;
        }

        var evalResult = ExpressionEvaluator.Evaluate(
            expressionText,
            this,
            new ExpressionValidationOptions
            {
                TypeRegistry = registry,
                ExpectedResultType = entry.Type,
                RequireDeclaredVariables = true,
                TargetPath = targetVariableName
            });
        if (!evalResult.IsSuccess)
        {
            foreach (var d in evalResult.Diagnostics)
            {
                diagnostics.AddDiagnostic(d);
            }
            return false;
        }

        if (!TryAssign(targetVariableName, evalResult.Value, out var assignDiag, typeCheck.InferredType, explicitScope))
        {
            if (assignDiag is not null)
            {
                diagnostics.AddDiagnostic(assignDiag);
            }
            return false;
        }

        evaluatedValue = entry.Value;
        return true;
    }

    /// <summary>
    /// Records a node output value in the evaluation context and, when <paramref name="assignToVariable"/> is specified,
    /// validates and propagates that output into the target variable.
    /// </summary>
    public bool PropagateNodeOutput(
        string nodeId,
        string outputName,
        object? value,
        AutomationTypeDescriptor? outputType,
        string? assignToVariable,
        out PackageValidationResult diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName);

        diagnostics = new PackageValidationResult();
        var effectiveOutType = outputType ?? VariableTypeHelper.InferValueType(value);
        object? normalizedOut = VariableTypeHelper.UnwrapJsonElement(value);

        _nodeOutputs[(nodeId, outputName)] = (normalizedOut, effectiveOutType);

        if (string.IsNullOrWhiteSpace(assignToVariable))
        {
            return true;
        }

        if (!TryAssign(assignToVariable, normalizedOut, out var assignDiag, outputType))
        {
            if (assignDiag is not null)
            {
                diagnostics.AddDiagnostic(assignDiag);
            }
            return false;
        }

        return true;
    }

    /// <summary>
    /// Propagates all declared outputs of a script node into the evaluation context and any bound <see cref="ScriptOutputDeclaration.AssignToVariable"/> targets.
    /// </summary>
    public bool PropagateScriptNodeOutputs(
        string nodeId,
        IEnumerable<ScriptOutputDeclaration>? declarations,
        IReadOnlyDictionary<string, object?> producedOutputs,
        out PackageValidationResult diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentNullException.ThrowIfNull(producedOutputs);

        diagnostics = new PackageValidationResult();
        if (declarations is null)
        {
            return true;
        }

        foreach (var decl in declarations)
        {
            if (decl is null || string.IsNullOrWhiteSpace(decl.Name))
            {
                continue;
            }

            AutomationTypeDescriptor? declaredOutType = null;
            if (!string.IsNullOrWhiteSpace(decl.Type))
            {
                if (!VariableTypeHelper.TryResolveVariableType(decl.Type, out var parsedType))
                {
                    diagnostics.AddError(
                        VariableDiagnosticCodes.UnsupportedVariableType,
                        $"Output '{decl.Name}' on node '{nodeId}' declares unsupported type '{decl.Type}'.",
                        $"{nodeId}.outputs.{decl.Name}");
                    continue;
                }
                declaredOutType = parsedType;
            }

            producedOutputs.TryGetValue(decl.Name, out object? rawVal);
            if (!PropagateNodeOutput(nodeId, decl.Name, rawVal, declaredOutType, decl.AssignToVariable, out var portDiags))
            {
                foreach (var d in portDiags.Diagnostics)
                {
                    diagnostics.AddDiagnostic(d);
                }
            }
        }

        return diagnostics.IsValid;
    }

    /// <summary>
    /// Resolves a <see cref="ScriptParameterValue"/> (literal, variable reference, node output reference, or expression)
    /// against the current variable store and node output context.
    /// </summary>
    public bool ResolveScriptParameterValue(
        ScriptParameterValue parameter,
        out object? resolvedValue,
        out PackageValidationResult diagnostics,
        AutomationTypeDescriptor? expectedParameterType = null,
        string? targetPath = null)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        resolvedValue = null;
        diagnostics = new PackageValidationResult();

        if (parameter.IsVariableReference)
        {
            if (!TryResolveVariableEntry(parameter.Variable!, out var entry, out var varDiag) || entry is null)
            {
                if (varDiag is not null)
                {
                    diagnostics.AddDiagnostic(varDiag);
                }
                return false;
            }

            resolvedValue = entry.Value;
            if (expectedParameterType is not null)
            {
                var compat = AutomationTypeCompatibility.Evaluate(entry.Type, expectedParameterType);
                if (!compat.IsAssignable ||
                    !VariableTypeHelper.TryValidateAndNormalizeValue(resolvedValue, expectedParameterType, out resolvedValue, out _))
                {
                    diagnostics.AddError(
                        VariableDiagnosticCodes.IncompatibleVariableAssignment,
                        $"Variable '{entry.Name}' of type '{entry.Type.ToCanonicalString()}' is incompatible with expected parameter type '{expectedParameterType.ToCanonicalString()}'.",
                        targetPath ?? parameter.Variable);
                    return false;
                }
            }

            return true;
        }

        if (parameter.IsNodeOutputReference)
        {
            string outPort = string.IsNullOrWhiteSpace(parameter.Output) ? GraphPortNames.Output : parameter.Output!;
            if (!TryGetNodeOutput(parameter.NodeId!, outPort, out resolvedValue))
            {
                diagnostics.AddError(
                    DiagnosticCodes.EvaluationContextValueNotFound,
                    $"Output '{outPort}' on node '{parameter.NodeId}' was not found in the evaluation context.",
                    targetPath ?? $"{parameter.NodeId}.{outPort}");
                return false;
            }

            if (expectedParameterType is not null &&
                !VariableTypeHelper.TryValidateAndNormalizeValue(resolvedValue, expectedParameterType, out resolvedValue, out var err))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Output '{outPort}' from node '{parameter.NodeId}' is incompatible with expected parameter type '{expectedParameterType.ToCanonicalString()}': {err}",
                    targetPath ?? $"{parameter.NodeId}.{outPort}");
                return false;
            }

            return true;
        }

        if (parameter.IsExpression)
        {
            var evalResult = ExpressionEvaluator.Evaluate(
                parameter.Expression!,
                this,
                new ExpressionValidationOptions
                {
                    TypeRegistry = BuildTypeRegistry(),
                    TargetPath = targetPath
                });
            if (!evalResult.IsSuccess)
            {
                foreach (var d in evalResult.Diagnostics)
                {
                    diagnostics.AddDiagnostic(d);
                }
                return false;
            }

            resolvedValue = evalResult.Value;
            if (expectedParameterType is not null &&
                !VariableTypeHelper.TryValidateAndNormalizeValue(resolvedValue, expectedParameterType, out resolvedValue, out var err))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Expression '{parameter.Expression}' evaluated to a value incompatible with '{expectedParameterType.ToCanonicalString()}': {err}",
                    targetPath ?? parameter.Expression);
                return false;
            }

            return true;
        }

        // Literal
        resolvedValue = VariableTypeHelper.UnwrapJsonElement(parameter.Value);
        if (expectedParameterType is not null &&
            !VariableTypeHelper.TryValidateAndNormalizeValue(resolvedValue, expectedParameterType, out resolvedValue, out var litErr))
        {
            diagnostics.AddError(
                VariableDiagnosticCodes.IncompatibleVariableAssignment,
                $"Literal parameter value is incompatible with '{expectedParameterType.ToCanonicalString()}': {litErr}",
                targetPath);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Executes a graph <c>variableRead</c> node, resolving the variable from the store, validating any <c>TypeHint</c>,
    /// and propagating the value to the node's <c>value</c> and <c>output</c> ports.
    /// </summary>
    public bool ExecuteGraphVariableRead(
        AutomationGraphNode node,
        out object? value,
        out PackageValidationResult diagnostics)
    {
        ArgumentNullException.ThrowIfNull(node);
        value = null;
        diagnostics = new PackageValidationResult();

        if (node.Variable is null || string.IsNullOrWhiteSpace(node.Variable.VariableName))
        {
            diagnostics.AddError(
                VariableDiagnosticCodes.InvalidVariableIdentifier,
                $"VariableRead node '{node.Id}' is missing a valid variableName.",
                node.Id);
            return false;
        }

        VariableScope? explicitScope = null;
        if (!string.IsNullOrWhiteSpace(node.Variable.Scope))
        {
            if (!VariableScopes.TryParse(node.Variable.Scope, VariableScope.Package, out var parsedScope))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.InvalidVariableScope,
                    $"VariableRead node '{node.Id}' specifies an invalid scope '{node.Variable.Scope}'.",
                    node.Id);
                return false;
            }
            explicitScope = parsedScope;
        }

        if (!TryResolveVariableEntry(node.Variable.VariableName, out var entry, out var resolveDiag, explicitScope) || entry is null)
        {
            if (resolveDiag is not null)
            {
                diagnostics.AddDiagnostic(resolveDiag);
            }
            return false;
        }

        if (!string.IsNullOrWhiteSpace(node.Variable.TypeHint))
        {
            if (!VariableTypeHelper.TryResolveVariableType(node.Variable.TypeHint, out var hintType))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"VariableRead node '{node.Id}' declares an invalid typeHint '{node.Variable.TypeHint}'.",
                    node.Id);
                return false;
            }

            var compat = AutomationTypeCompatibility.Evaluate(entry.Type, hintType);
            if (!compat.IsAssignable)
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"VariableRead node '{node.Id}' typeHint '{hintType.ToCanonicalString()}' is incompatible with variable '{entry.Name}' of type '{entry.Type.ToCanonicalString()}'.",
                    node.Id);
                return false;
            }
        }

        value = entry.Value;
        _nodeOutputs[(node.Id, GraphPortNames.Value)] = (value, entry.Type);
        _nodeOutputs[(node.Id, GraphPortNames.Output)] = (value, entry.Type);
        return true;
    }

    /// <summary>
    /// Executes a graph <c>variableWrite</c> node, assigning the value from an incoming edge, inline expression,
    /// or literal value into the target variable, and propagating the written value to the node's output ports.
    /// </summary>
    public bool ExecuteGraphVariableWrite(
        AutomationGraphNode node,
        object? incomingEdgeValue,
        AutomationTypeDescriptor? incomingEdgeType,
        out object? writtenValue,
        out PackageValidationResult diagnostics,
        bool hasIncomingEdgeValue = false)
    {
        ArgumentNullException.ThrowIfNull(node);
        writtenValue = null;
        diagnostics = new PackageValidationResult();

        if (node.Variable is null || string.IsNullOrWhiteSpace(node.Variable.VariableName))
        {
            diagnostics.AddError(
                VariableDiagnosticCodes.InvalidVariableIdentifier,
                $"VariableWrite node '{node.Id}' is missing a valid variableName.",
                node.Id);
            return false;
        }

        VariableScope? explicitScope = null;
        if (!string.IsNullOrWhiteSpace(node.Variable.Scope))
        {
            if (!VariableScopes.TryParse(node.Variable.Scope, VariableScope.Package, out var parsedScope))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.InvalidVariableScope,
                    $"VariableWrite node '{node.Id}' specifies an invalid scope '{node.Variable.Scope}'.",
                    node.Id);
                return false;
            }
            explicitScope = parsedScope;
        }

        if (!string.IsNullOrWhiteSpace(node.Variable.TypeHint))
        {
            if (!VariableTypeHelper.TryResolveVariableType(node.Variable.TypeHint, out var hintType))
            {
                diagnostics.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"VariableWrite node '{node.Id}' declares an invalid typeHint '{node.Variable.TypeHint}'.",
                    node.Id);
                return false;
            }

            if (incomingEdgeType is not null)
            {
                var hintCompat = AutomationTypeCompatibility.Evaluate(incomingEdgeType, hintType);
                if (!hintCompat.IsAssignable)
                {
                    diagnostics.AddError(
                        VariableDiagnosticCodes.IncompatibleVariableAssignment,
                        $"VariableWrite node '{node.Id}' incoming value of type '{incomingEdgeType.ToCanonicalString()}' is incompatible with typeHint '{hintType.ToCanonicalString()}'.",
                        node.Id);
                    return false;
                }
            }
        }

        bool hasIncoming = hasIncomingEdgeValue || incomingEdgeValue is not null;
        if (!hasIncoming && !string.IsNullOrWhiteSpace(node.Variable.Expression))
        {
            if (!PropagateExpressionToVariable(
                    node.Variable.VariableName,
                    node.Variable.Expression,
                    out writtenValue,
                    out diagnostics,
                    explicitScope))
            {
                return false;
            }
        }
        else
        {
            object? candidateValue = hasIncoming ? incomingEdgeValue : node.Variable.Value;
            if (!TryAssign(node.Variable.VariableName, candidateValue, out var assignDiag, incomingEdgeType, explicitScope))
            {
                if (assignDiag is not null)
                {
                    diagnostics.AddDiagnostic(assignDiag);
                }
                return false;
            }

            TryGetValue(node.Variable.VariableName, out writtenValue, out _, explicitScope);
        }

        if (TryResolveVariableEntry(node.Variable.VariableName, out var entry, out _, explicitScope) && entry is not null)
        {
            _nodeOutputs[(node.Id, GraphPortNames.Value)] = (writtenValue, entry.Type);
            _nodeOutputs[(node.Id, GraphPortNames.Output)] = (writtenValue, entry.Type);
        }

        return true;
    }

    /// <summary>
    /// Sets a service property value in the evaluation context.
    /// </summary>
    public void SetServiceProperty(string serviceId, string propertyId, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyId);
        _serviceProperties[(serviceId, propertyId)] = VariableTypeHelper.UnwrapJsonElement(value);
    }

    /// <summary>
    /// Builds an <see cref="AutomationTypeRegistry"/> populated with all currently active variable declarations
    /// and recorded node output types, respecting inner-to-outer scope precedence.
    /// </summary>
    public AutomationTypeRegistry BuildTypeRegistry(AutomationTypeRegistry? baseRegistry = null)
    {
        var registry = baseRegistry ?? new AutomationTypeRegistry();

        // Register from outermost to innermost so inner scopes override outer scopes
        foreach (var kvp in _environmentScope)
        {
            registry.RegisterVariable(kvp.Key, kvp.Value.Type);
        }

        foreach (var kvp in _packageScope)
        {
            registry.RegisterVariable(kvp.Key, kvp.Value.Type);
        }

        if (_workflowScope is not null)
        {
            foreach (var kvp in _workflowScope)
            {
                registry.RegisterVariable(kvp.Key, kvp.Value.Type);
            }
        }

        foreach (var localFrame in _localScopes)
        {
            foreach (var kvp in localFrame)
            {
                registry.RegisterVariable(kvp.Key, kvp.Value.Type);
            }
        }

        foreach (var ((nodeId, outputName), (_, outType)) in _nodeOutputs)
        {
            registry.RegisterNodeOutput(nodeId, outputName, outType);
        }

        return registry;
    }

    // -----------------------------------------------------------------
    // IServiceVariables Implementation
    // -----------------------------------------------------------------

    public bool TryGet<T>(string name, out T? value)
    {
        value = default;
        if (!TryGetValue(name, out object? raw, out _))
        {
            return false;
        }

        if (raw is null)
        {
            return default(T) is null;
        }

        if (raw is T typed)
        {
            value = typed;
            return true;
        }

        try
        {
            value = (T)Convert.ChangeType(raw, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T), CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public T? Get<T>(string name) =>
        TryGet<T>(name, out var value)
            ? value
            : throw new KeyNotFoundException($"Variable '{name}' was not found or cannot be converted to '{typeof(T).Name}'.");

    public void Set<T>(string name, T? value)
    {
        if (!TryAssign(name, value, out var diagnostic))
        {
            throw new InvalidOperationException(diagnostic?.Message ?? $"Could not assign variable '{name}'.");
        }
    }

    public IReadOnlyDictionary<string, object?> GetAll()
    {
        var snapshot = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in _environmentScope)
        {
            snapshot[kvp.Key] = kvp.Value.Value;
        }

        foreach (var kvp in _packageScope)
        {
            snapshot[kvp.Key] = kvp.Value.Value;
        }

        if (_workflowScope is not null)
        {
            foreach (var kvp in _workflowScope)
            {
                snapshot[kvp.Key] = kvp.Value.Value;
            }
        }

        foreach (var localFrame in _localScopes)
        {
            foreach (var kvp in localFrame)
            {
                snapshot[kvp.Key] = kvp.Value.Value;
            }
        }

        return snapshot;
    }

    // -----------------------------------------------------------------
    // IExpressionEvaluationContext Implementation
    // -----------------------------------------------------------------

    public bool TryResolveVariable(string variableName, out ExpressionValue value)
    {
        if (TryResolveVariableEntry(variableName, out var entry, out _) && entry is not null)
        {
            value = ExpressionValue.FromObject(entry.Value, entry.Type);
            return true;
        }

        value = ExpressionValue.Null;
        return false;
    }

    public bool TryResolveNodeOutput(string nodeId, string outputName, out ExpressionValue value)
    {
        if (!string.IsNullOrWhiteSpace(nodeId) &&
            !string.IsNullOrWhiteSpace(outputName) &&
            _nodeOutputs.TryGetValue((nodeId, outputName), out var entry))
        {
            value = ExpressionValue.FromObject(entry.Value, entry.Type);
            return true;
        }

        if (!string.IsNullOrWhiteSpace(nodeId) &&
            !string.IsNullOrWhiteSpace(outputName) &&
            _nodeOutputs.TryGetValue((nodeId, GraphPortNames.Output), out var defaultPortEntry))
        {
            var defaultExprVal = ExpressionValue.FromObject(defaultPortEntry.Value, defaultPortEntry.Type);
            if (TryResolveProperty(defaultExprVal, outputName, out var propVal))
            {
                value = propVal;
                return true;
            }
        }

        value = ExpressionValue.Null;
        return false;
    }

    public bool TryResolveProperty(ExpressionValue targetValue, string propertyName, out ExpressionValue value)
    {
        ArgumentNullException.ThrowIfNull(targetValue);

        if (string.IsNullOrWhiteSpace(propertyName) || targetValue.IsNull)
        {
            value = ExpressionValue.Null;
            return false;
        }

        if (targetValue.Value is ExpressionStructuredValue structured &&
            structured.TryGetProperty(propertyName, out var structProp))
        {
            value = structProp;
            return true;
        }

        if (targetValue.Value is IReadOnlyDictionary<string, ExpressionValue> typedDict &&
            typedDict.TryGetValue(propertyName, out var dictVal))
        {
            value = dictVal;
            return true;
        }

        if (targetValue.Value is IReadOnlyDictionary<string, object?> objDict &&
            objDict.TryGetValue(propertyName, out var rawVal))
        {
            value = ExpressionValue.FromObject(rawVal);
            return true;
        }

        value = ExpressionValue.Null;
        return false;
    }

    public bool TryGetVariable(string name, out object? value) =>
        TryGetValue(name, out value, out _);

    public bool TryGetNodeOutput(string nodeId, string outputName, out object? value)
    {
        if (_nodeOutputs.TryGetValue((nodeId, outputName), out var entry))
        {
            value = entry.Value;
            return true;
        }

        value = null;
        return false;
    }

    public bool TryGetProperty(string serviceId, string propertyId, out object? value) =>
        _serviceProperties.TryGetValue((serviceId, propertyId), out value);

    // -----------------------------------------------------------------
    // Private Helpers
    // -----------------------------------------------------------------

    private Dictionary<string, VariableRuntimeEntry> GetOrCreateScopeDictionary(VariableScope scope) =>
        scope switch
        {
            VariableScope.Environment => _environmentScope,
            VariableScope.Package => _packageScope,
            VariableScope.Workflow => _workflowScope ??= new Dictionary<string, VariableRuntimeEntry>(StringComparer.OrdinalIgnoreCase),
            VariableScope.Local => _localScopes.Count > 0
                ? _localScopes[^1]
                : CreateAndPushLocalScope(),
            _ => _packageScope
        };

    private Dictionary<string, VariableRuntimeEntry> CreateAndPushLocalScope()
    {
        var frame = new Dictionary<string, VariableRuntimeEntry>(StringComparer.OrdinalIgnoreCase);
        _localScopes.Add(frame);
        return frame;
    }

    private bool IsDeclaredInActiveScopes(string name, bool excludeWorkflow = false)
    {
        for (int i = _localScopes.Count - 1; i >= 0; i--)
        {
            if (_localScopes[i].ContainsKey(name))
            {
                return true;
            }
        }

        if (!excludeWorkflow && _workflowScope is not null && _workflowScope.ContainsKey(name))
        {
            return true;
        }

        return _packageScope.ContainsKey(name) || _environmentScope.ContainsKey(name);
    }

    private bool TryResolveInExplicitScope(
        string name,
        VariableScope explicitScope,
        out VariableRuntimeEntry? entry,
        out PackageDiagnostic? diagnostic)
    {
        entry = null;
        diagnostic = null;

        switch (explicitScope)
        {
            case VariableScope.Environment:
                if (_environmentScope.TryGetValue(name, out entry))
                {
                    return true;
                }
                break;

            case VariableScope.Package:
                if (_packageScope.TryGetValue(name, out entry))
                {
                    return true;
                }
                break;

            case VariableScope.Workflow:
                if (_workflowScope is null)
                {
                    diagnostic = new PackageDiagnostic(
                        VariableDiagnosticCodes.InaccessibleVariableScope,
                        $"Variable '{name}' in scope 'workflow' is not accessible because no workflow scope is active.",
                        DiagnosticSeverity.Error,
                        name);
                    return false;
                }
                if (_workflowScope.TryGetValue(name, out entry))
                {
                    return true;
                }
                break;

            case VariableScope.Local:
                if (_localScopes.Count == 0)
                {
                    diagnostic = new PackageDiagnostic(
                        VariableDiagnosticCodes.InaccessibleVariableScope,
                        $"Variable '{name}' in scope 'local' is not accessible because no local scope is active.",
                        DiagnosticSeverity.Error,
                        name);
                    return false;
                }
                for (int i = _localScopes.Count - 1; i >= 0; i--)
                {
                    if (_localScopes[i].TryGetValue(name, out entry))
                    {
                        return true;
                    }
                }
                break;
        }

        diagnostic = new PackageDiagnostic(
            VariableDiagnosticCodes.UnresolvedVariableReference,
            $"Variable '{name}' was not found in scope '{VariableScopes.ToCanonicalString(explicitScope)}'.",
            DiagnosticSeverity.Error,
            name);
        return false;
    }

    private bool TryComputeInitialValue(
        AutomationVariableDeclaration decl,
        AutomationTypeDescriptor varType,
        IEnvironmentVariableProvider environmentProvider,
        IReadOnlyDictionary<string, object?>? initialOverrides,
        string targetPath,
        PackageValidationResult result,
        out object? initialValue)
    {
        initialValue = null;

        // 1. Check explicit runtime override
        if (initialOverrides is not null && initialOverrides.TryGetValue(decl.Name, out object? overrideVal))
        {
            if (!VariableTypeHelper.TryValidateAndNormalizeValue(overrideVal, varType, out initialValue, out var err, decl.Type))
            {
                result.AddError(
                    VariableDiagnosticCodes.IncompatibleInitialValue,
                    $"Initial override value for variable '{decl.Name}' is incompatible with declared type '{varType.ToCanonicalString()}': {err}",
                    targetPath);
                return false;
            }
            return true;
        }

        // 2. Check environment variable binding (explicit property or inline "$env:VAR" on DefaultValue)
        string? boundEnvName = decl.EnvironmentVariable;
        bool isInlineEnvDefault = false;
        if (string.IsNullOrWhiteSpace(boundEnvName) && decl.DefaultValue is string defaultStr)
        {
            if (VariableTypeHelper.TryExtractInlineEnvironmentReference(defaultStr, out string extractedEnv))
            {
                boundEnvName = extractedEnv;
                isInlineEnvDefault = true;
            }
            else if (VariableTypeHelper.StartsWithEnvironmentPrefix(defaultStr))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                    $"Variable '{decl.Name}' contains a malformed environment variable reference.",
                    targetPath);
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(boundEnvName))
        {
            if (!VariableTypeHelper.IsValidIdentifier(boundEnvName))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                    $"Variable '{decl.Name}' references an invalid environment variable identifier '{boundEnvName}'.",
                    targetPath);
                return false;
            }

            if (environmentProvider.TryGetEnvironmentVariable(boundEnvName, out string? envText))
            {
                if (!EnvironmentValueConverter.TryConvertStringValue(
                        boundEnvName,
                        envText,
                        varType,
                        out initialValue,
                        out var envDiag,
                        isRequired: decl.Required,
                        rawDeclaredType: decl.Type,
                        targetPath: targetPath))
                {
                    if (envDiag is not null)
                    {
                        result.AddDiagnostic(envDiag);
                    }
                    return false;
                }
                return true;
            }

            // Environment variable not found in provider; check if already resolved in _environmentScope (e.g. from manifest.Environment defaultValue)
            if (_environmentScope.TryGetValue(boundEnvName, out var envEntry) && envEntry.Value is not null)
            {
                if (envEntry.Value is string envFallbackText)
                {
                    if (!EnvironmentValueConverter.TryConvertStringValue(
                            boundEnvName,
                            envFallbackText,
                            varType,
                            out initialValue,
                            out var envDiag,
                            isRequired: decl.Required,
                            rawDeclaredType: decl.Type,
                            targetPath: targetPath))
                    {
                        if (envDiag is not null)
                        {
                            result.AddDiagnostic(envDiag);
                        }
                        return false;
                    }
                    return true;
                }

                if (VariableTypeHelper.TryValidateAndNormalizeValue(envEntry.Value, varType, out initialValue, out _, decl.Type))
                {
                    return true;
                }
            }

            // Fall back to DefaultValue if provided (and not itself the inline $env: string)
            if (!isInlineEnvDefault && decl.DefaultValue is not null)
            {
                if (!VariableTypeHelper.TryValidateAndNormalizeValue(decl.DefaultValue, varType, out initialValue, out var defErr, decl.Type))
                {
                    result.AddError(
                        VariableDiagnosticCodes.IncompatibleInitialValue,
                        $"Default value for variable '{decl.Name}' is incompatible with declared type '{varType.ToCanonicalString()}': {defErr}",
                        targetPath);
                    return false;
                }
                return true;
            }

            if (decl.Required)
            {
                result.AddError(
                    VariableDiagnosticCodes.MissingRequiredEnvironmentVariable,
                    $"Variable '{decl.Name}' requires environment variable '{boundEnvName}', which was not found and has no fallback default value.",
                    targetPath);
                return false;
            }

            initialValue = VariableTypeHelper.GetCanonicalDefaultValue(varType);
            return true;
        }

        // 3. Check InitialExpression
        if (!string.IsNullOrWhiteSpace(decl.InitialExpression))
        {
            var registry = BuildTypeRegistry();
            var typeCheck = ExpressionTypeChecker.Validate(
                decl.InitialExpression,
                new ExpressionValidationOptions
                {
                    TypeRegistry = registry,
                    ExpectedResultType = varType,
                    RequireDeclaredVariables = true,
                    TargetPath = targetPath
                });

            if (!typeCheck.IsValid)
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidInitialExpression,
                    $"Variable '{decl.Name}' has an invalid initialExpression '{decl.InitialExpression}': {typeCheck.Diagnostics.FirstOrDefault()?.Message}",
                    targetPath);
                foreach (var d in typeCheck.Diagnostics)
                {
                    result.AddDiagnostic(d);
                }
                return false;
            }

            var evalResult = ExpressionEvaluator.Evaluate(
                decl.InitialExpression,
                this,
                new ExpressionValidationOptions
                {
                    TypeRegistry = BuildTypeRegistry(),
                    TargetPath = targetPath
                });
            if (!evalResult.IsSuccess)
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidInitialExpression,
                    $"Variable '{decl.Name}' initialExpression '{decl.InitialExpression}' failed evaluation.",
                    targetPath);
                foreach (var d in evalResult.Diagnostics)
                {
                    result.AddDiagnostic(d);
                }
                return false;
            }

            if (!VariableTypeHelper.TryValidateAndNormalizeValue(evalResult.Value, varType, out initialValue, out var exprValErr, decl.Type))
            {
                result.AddError(
                    VariableDiagnosticCodes.IncompatibleInitialValue,
                    $"Variable '{decl.Name}' initialExpression evaluated to a value incompatible with '{varType.ToCanonicalString()}': {exprValErr}",
                    targetPath);
                return false;
            }

            return true;
        }

        // 4. Check DefaultValue / HasExplicitNullDefault
        if (decl.DefaultValue is not null || decl.HasExplicitNullDefault)
        {
            if (!VariableTypeHelper.TryValidateAndNormalizeValue(decl.DefaultValue, varType, out initialValue, out var defErr, decl.Type))
            {
                result.AddError(
                    VariableDiagnosticCodes.IncompatibleInitialValue,
                    $"Initial/default value for variable '{decl.Name}' is incompatible with declared type '{varType.ToCanonicalString()}': {defErr}",
                    targetPath);
                return false;
            }
            return true;
        }

        // 5. No value provided
        if (decl.Required || decl.ReadOnly)
        {
            result.AddError(
                VariableDiagnosticCodes.MissingRequiredVariableValue,
                $"Variable '{decl.Name}' is {(decl.Required ? "required" : "read-only")} and was not provided an initial value, defaultValue, environmentVariable, or initialExpression.",
                targetPath);
            return false;
        }

        initialValue = VariableTypeHelper.GetCanonicalDefaultValue(varType);
        return true;
    }

    private static List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)> OrderByExpressionDependencies(
        List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)> items,
        PackageValidationResult result)
    {
        if (items.Count <= 1 || items.All(i => string.IsNullOrWhiteSpace(i.Decl.InitialExpression)))
        {
            return items;
        }

        var byName = items.ToDictionary(i => i.Decl.Name, StringComparer.OrdinalIgnoreCase);
        var dependencies = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            var deps = new List<string>();
            if (!string.IsNullOrWhiteSpace(item.Decl.InitialExpression) &&
                ExpressionParser.TryParse(item.Decl.InitialExpression, out var ast, out _) &&
                ast is not null)
            {
                foreach (string refVar in ExtractReferencedVariableNames(ast))
                {
                    if (byName.ContainsKey(refVar))
                    {
                        deps.Add(refVar);
                    }
                }
            }
            dependencies[item.Decl.Name] = deps;
        }

        var ordered = new List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cycleNodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            VisitNode(item.Decl.Name);
        }

        return ordered;

        void VisitNode(string name)
        {
            if (visited.Contains(name) || cycleNodes.Contains(name))
            {
                return;
            }

            if (!visiting.Add(name))
            {
                cycleNodes.Add(name);
                result.AddError(
                    VariableDiagnosticCodes.CircularVariableInitialization,
                    $"Circular dependency detected in variable initialization expression for '{name}'.",
                    name);
                return;
            }

            if (dependencies.TryGetValue(name, out var deps))
            {
                foreach (string dep in deps)
                {
                    VisitNode(dep);
                    if (cycleNodes.Contains(dep))
                    {
                        cycleNodes.Add(name);
                    }
                }
            }

            visiting.Remove(name);
            if (!cycleNodes.Contains(name))
            {
                visited.Add(name);
                ordered.Add(byName[name]);
            }
        }
    }

    internal static IEnumerable<string> ExtractReferencedVariableNames(ExpressionNode node)
    {
        switch (node)
        {
            case VariableReferenceExpression varRef:
                yield return varRef.VariableName;
                break;

            case UnaryExpression unary:
                foreach (var n in ExtractReferencedVariableNames(unary.Operand))
                {
                    yield return n;
                }
                break;

            case BinaryExpression binary:
                foreach (var n in ExtractReferencedVariableNames(binary.Left))
                {
                    yield return n;
                }
                foreach (var n in ExtractReferencedVariableNames(binary.Right))
                {
                    yield return n;
                }
                break;

            case PropertyAccessExpression propAccess:
                foreach (var n in ExtractReferencedVariableNames(propAccess.Target))
                {
                    yield return n;
                }
                break;

            case GroupExpression group:
                foreach (var n in ExtractReferencedVariableNames(group.InnerExpression))
                {
                    yield return n;
                }
                break;
        }
    }

    private sealed class ScopeLease(Action onDispose) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                onDispose();
            }
        }
    }

    private sealed class NodeOutputKeyComparer : IEqualityComparer<(string Left, string Right)>
    {
        public static readonly NodeOutputKeyComparer Instance = new();

        public bool Equals((string Left, string Right) x, (string Left, string Right) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Left, y.Left) &&
            StringComparer.OrdinalIgnoreCase.Equals(x.Right, y.Right);

        public int GetHashCode((string Left, string Right) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Left ?? string.Empty),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Right ?? string.Empty));
    }
}

/// <summary>
/// Represents an active loop iteration scope managing <c>itemVariable</c> and <c>indexVariable</c> lifecycles.
/// </summary>
public sealed class LoopIterationScope : IDisposable
{
    private readonly AutomationVariableStore _store;
    private readonly Dictionary<string, VariableRuntimeEntry> _frame;
    private readonly string? _itemVariableName;
    private readonly AutomationTypeDescriptor _itemType;
    private readonly string? _indexVariableName;
    private int _disposed;

    internal LoopIterationScope(
        AutomationVariableStore store,
        Dictionary<string, VariableRuntimeEntry> frame,
        string? itemVariableName,
        AutomationTypeDescriptor itemType,
        string? indexVariableName)
    {
        _store = store;
        _frame = frame;
        _itemVariableName = itemVariableName;
        _itemType = itemType;
        _indexVariableName = indexVariableName;
    }

    /// <summary>
    /// Updates the loop iteration variables for the next iteration step.
    /// </summary>
    public bool TryAdvanceIteration(object? nextItemValue, int nextIndex, out PackageDiagnostic? diagnostic)
    {
        diagnostic = null;
        if (_disposed != 0)
        {
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.InaccessibleVariableScope,
                "Cannot advance loop iteration because the loop scope has already ended.",
                DiagnosticSeverity.Error,
                _itemVariableName ?? _indexVariableName);
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_itemVariableName) &&
            _frame.TryGetValue(_itemVariableName, out var itemEntry))
        {
            if (!VariableTypeHelper.TryValidateAndNormalizeValue(nextItemValue, _itemType, out var normItem, out var err))
            {
                diagnostic = new PackageDiagnostic(
                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                    $"Loop iteration item value is incompatible with '{_itemType.ToCanonicalString()}': {err}",
                    DiagnosticSeverity.Error,
                    _itemVariableName);
                return false;
            }
            itemEntry.Value = normItem;
        }

        if (!string.IsNullOrWhiteSpace(_indexVariableName) &&
            _frame.TryGetValue(_indexVariableName, out var indexEntry))
        {
            indexEntry.Value = nextIndex;
        }

        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _store.EndLocalScope();
        }
    }
}
