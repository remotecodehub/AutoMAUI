using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Options for validating variable declarations, environment bindings, scopes,
/// initializations, assignments, and cross-document references (Issue #4).
/// </summary>
public sealed class VariableValidationOptions
{
    /// <summary>
    /// Container scope in which the variable declarations reside. Defaults to <see cref="VariableScope.Package"/>.
    /// </summary>
    public VariableScope ContainerScope { get; init; } = VariableScope.Package;

    /// <summary>
    /// Logical source path for diagnostics.
    /// </summary>
    public string SourcePath { get; init; } = "index.json";

    /// <summary>
    /// Optional type registry for resolving custom structured service types and upstream node outputs.
    /// </summary>
    public AutomationTypeRegistry? TypeRegistry { get; init; }

    /// <summary>
    /// Whether custom structured <c>service/...</c> types must be registered in <see cref="TypeRegistry"/>.
    /// </summary>
    public bool RequireRegisteredCustomTypes { get; init; }

    /// <summary>
    /// Optional outer package variable declarations visible when validating workflow or local scopes.
    /// </summary>
    public IReadOnlyList<AutomationVariableDeclaration>? OuterPackageVariables { get; init; }

    /// <summary>
    /// Optional declared environment variables from <c>index.json</c>.
    /// </summary>
    public IReadOnlyList<AutomationEnvironmentVariableDeclaration>? DeclaredEnvironmentVariables { get; init; }

    /// <summary>
    /// Whether <see cref="AutomationVariableDeclaration.EnvironmentVariable"/> references must exist in <see cref="DeclaredEnvironmentVariables"/>.
    /// </summary>
    public bool RequireDeclaredEnvironmentVariables { get; init; }

    /// <summary>
    /// Whether all variable references in graph nodes, script parameters, outputs, and expressions must resolve to declared variables.
    /// </summary>
    public bool RequireDeclaredVariables { get; init; } = true;

    /// <summary>
    /// Optional custom allowed type aliases (for backward-compatible <c>SupportedVariableTypes</c> option overrides).
    /// </summary>
    public IReadOnlySet<string>? CustomAllowedTypeAliases { get; init; }

    /// <summary>
    /// Optional legacy diagnostic code to emit alongside <c>VAR*</c> when a declaration is invalid (e.g., <c>PKG072</c> or <c>SCR021</c>).
    /// </summary>
    public string? LegacyInvalidDeclarationCode { get; init; }

    /// <summary>
    /// Optional legacy diagnostic code to emit alongside <c>VAR002</c> when a duplicate declaration is found (e.g., <c>PKG073</c> or <c>SCR022</c>).
    /// </summary>
    public string? LegacyDuplicateDeclarationCode { get; init; }
}

/// <summary>
/// Validates automation variable declarations, environment bindings, scopes, initial expressions,
/// assignments, and cross-document consistency across manifests, graphs, and scripts (Issue #4).
/// </summary>
public static class AutomationVariableValidator
{
    /// <summary>
    /// Validates a collection of <see cref="AutomationEnvironmentVariableDeclaration"/> entries.
    /// </summary>
    public static PackageValidationResult ValidateEnvironmentDeclarations(
        IEnumerable<AutomationEnvironmentVariableDeclaration>? declarations,
        string sourcePath = "index.json",
        bool emitLegacyManifestCodes = false)
    {
        var result = new PackageValidationResult();
        ValidateEnvironmentDeclarationsInto(declarations, result, sourcePath, emitLegacyManifestCodes);
        return result;
    }

    /// <summary>
    /// Validates a collection of <see cref="AutomationEnvironmentVariableDeclaration"/> entries into an existing <see cref="PackageValidationResult"/>.
    /// </summary>
    public static void ValidateEnvironmentDeclarationsInto(
        IEnumerable<AutomationEnvironmentVariableDeclaration>? declarations,
        PackageValidationResult result,
        string sourcePath = "index.json",
        bool emitLegacyManifestCodes = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (declarations is null)
        {
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var env in declarations)
        {
            if (env is null)
            {
                continue;
            }

            if (!VariableTypeHelper.IsValidIdentifier(env.Name))
            {
                if (emitLegacyManifestCodes)
                {
                    result.AddError(
                        DiagnosticCodes.InvalidEnvironmentDeclaration,
                        $"Environment variable name '{env.Name}' is missing or invalid. Must match ^[A-Za-z_][A-Za-z0-9_]*$.",
                        sourcePath);
                }
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Environment variable name '{env.Name}' is missing or invalid. Must match ^[A-Za-z_][A-Za-z0-9_]*$.",
                    sourcePath);
                continue;
            }

            if (!seen.Add(env.Name))
            {
                if (emitLegacyManifestCodes)
                {
                    result.AddError(
                        DiagnosticCodes.DuplicateEnvironmentDeclaration,
                        $"Duplicate environment variable declaration '{env.Name}'.",
                        sourcePath);
                }
                result.AddError(
                    VariableDiagnosticCodes.DuplicateVariableInScope,
                    $"Duplicate environment variable declaration '{env.Name}'.",
                    sourcePath);
                continue;
            }

            if (!env.TryResolveTypeDescriptor(out var envType))
            {
                if (emitLegacyManifestCodes)
                {
                    result.AddError(
                        DiagnosticCodes.InvalidEnvironmentDeclaration,
                        $"Environment variable '{env.Name}' declares unsupported type '{env.Type}'.",
                        sourcePath);
                }
                result.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"Environment variable '{env.Name}' declares unsupported type '{env.Type}'.",
                    sourcePath);
                continue;
            }

            if (env.DefaultValue is not null)
            {
                if (!EnvironmentValueConverter.TryConvertStringValue(
                        env.Name,
                        env.DefaultValue,
                        envType,
                        out _,
                        out var convDiag,
                        isRequired: env.Required,
                        rawDeclaredType: env.Type,
                        targetPath: sourcePath) && convDiag is not null)
                {
                    result.AddDiagnostic(convDiag);
                }
            }
        }
    }

    /// <summary>
    /// Validates a collection of <see cref="AutomationVariableDeclaration"/> entries.
    /// </summary>
    public static PackageValidationResult ValidateVariableDeclarations(
        IEnumerable<AutomationVariableDeclaration>? declarations,
        VariableValidationOptions? options = null)
    {
        var result = new PackageValidationResult();
        ValidateVariableDeclarationsInto(declarations, result, options);
        return result;
    }

    /// <summary>
    /// Validates a collection of <see cref="AutomationVariableDeclaration"/> entries into an existing <see cref="PackageValidationResult"/>.
    /// </summary>
    public static void ValidateVariableDeclarationsInto(
        IEnumerable<AutomationVariableDeclaration>? declarations,
        PackageValidationResult result,
        VariableValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (declarations is null)
        {
            return;
        }

        options ??= new VariableValidationOptions();
        var registry = options.TypeRegistry ?? new AutomationTypeRegistry();

        // Populate outer package variables and declared environment variables for reference & shadowing checks
        var outerPackageVars = new Dictionary<string, (AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type)>(StringComparer.OrdinalIgnoreCase);
        if (options.OuterPackageVariables is not null)
        {
            foreach (var pkgVar in options.OuterPackageVariables)
            {
                if (pkgVar is not null &&
                    VariableTypeHelper.IsValidIdentifier(pkgVar.Name) &&
                    pkgVar.TryResolveTypeDescriptor(out var pkgType, options.CustomAllowedTypeAliases))
                {
                    outerPackageVars[pkgVar.Name] = (pkgVar, pkgType);
                    registry.RegisterVariable(pkgVar.Name, pkgType);
                }
            }
        }

        var declaredEnvVars = new Dictionary<string, AutomationEnvironmentVariableDeclaration>(StringComparer.OrdinalIgnoreCase);
        if (options.DeclaredEnvironmentVariables is not null)
        {
            foreach (var env in options.DeclaredEnvironmentVariables)
            {
                if (env is not null && VariableTypeHelper.IsValidIdentifier(env.Name))
                {
                    declaredEnvVars[env.Name] = env;
                    if (env.TryResolveTypeDescriptor(out var envType))
                    {
                        registry.RegisterVariable(env.Name, envType);
                    }
                }
            }
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var validDeclarations = new List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)>();

        foreach (var v in declarations)
        {
            if (v is null)
            {
                continue;
            }

            if (!VariableTypeHelper.IsValidIdentifier(v.Name))
            {
                EmitLegacyIfConfigured(result, options.LegacyInvalidDeclarationCode,
                    $"Variable name '{v.Name}' is missing or invalid. Must match ^[A-Za-z_][A-Za-z0-9_]*$.",
                    options.SourcePath);
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Variable name '{v.Name}' is missing or invalid. Must match ^[A-Za-z_][A-Za-z0-9_]*$.",
                    options.SourcePath);
                continue;
            }

            if (!seenNames.Add(v.Name))
            {
                EmitLegacyIfConfigured(result, options.LegacyDuplicateDeclarationCode,
                    $"Duplicate variable declaration '{v.Name}' in scope '{VariableScopes.ToCanonicalString(options.ContainerScope)}'.",
                    options.SourcePath);
                result.AddError(
                    VariableDiagnosticCodes.DuplicateVariableInScope,
                    $"Duplicate variable declaration '{v.Name}' in scope '{VariableScopes.ToCanonicalString(options.ContainerScope)}'.",
                    options.SourcePath);
                continue;
            }

            if (!v.TryResolveScope(options.ContainerScope, out var resolvedScope) ||
                !VariableScopes.IsScopeValidForContainer(resolvedScope, options.ContainerScope))
            {
                EmitLegacyIfConfigured(result, options.LegacyInvalidDeclarationCode,
                    $"Variable '{v.Name}' declares invalid scope '{v.Scope}' for container '{VariableScopes.ToCanonicalString(options.ContainerScope)}'.",
                    options.SourcePath);
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableScope,
                    $"Variable '{v.Name}' declares invalid scope '{v.Scope}' for container '{VariableScopes.ToCanonicalString(options.ContainerScope)}'.",
                    options.SourcePath);
                continue;
            }

            if (resolvedScope != VariableScope.Package &&
                outerPackageVars.TryGetValue(v.Name, out var outerPkg) &&
                outerPkg.Decl.ReadOnly)
            {
                result.AddError(
                    VariableDiagnosticCodes.ConflictingVariableDeclaration,
                    $"Variable '{v.Name}' in scope '{VariableScopes.ToCanonicalString(resolvedScope)}' cannot shadow read-only package variable '{outerPkg.Decl.Name}'.",
                    options.SourcePath);
                continue;
            }

            // Validate type descriptor (or custom allowed set if strictly constrained)
            bool isCustomRestrictedSet = options.CustomAllowedTypeAliases is not null &&
                                         !IsDefaultVariableTypeSet(options.CustomAllowedTypeAliases);

            if (isCustomRestrictedSet && !options.CustomAllowedTypeAliases!.Contains(v.Type ?? string.Empty))
            {
                EmitLegacyIfConfigured(result, options.LegacyInvalidDeclarationCode,
                    $"Variable '{v.Name}' has unsupported type '{v.Type}'.",
                    options.SourcePath);
                result.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"Variable '{v.Name}' has unsupported type '{v.Type}'.",
                    options.SourcePath);
                continue;
            }

            if (!v.TryResolveTypeDescriptor(out var varType, options.CustomAllowedTypeAliases))
            {
                EmitLegacyIfConfigured(result, options.LegacyInvalidDeclarationCode,
                    $"Variable '{v.Name}' has unsupported or invalid type '{v.Type}'.",
                    options.SourcePath);
                result.AddError(
                    VariableDiagnosticCodes.UnsupportedVariableType,
                    $"Variable '{v.Name}' has unsupported or invalid type '{v.Type}'.",
                    options.SourcePath);
                continue;
            }

            if (options.RequireRegisteredCustomTypes)
            {
                registry.ValidateTypeDescriptorInto(varType, true, $"{options.SourcePath}:{v.Name}", result);
            }

            // Check conflicting initialization sources
            if (!string.IsNullOrWhiteSpace(v.EnvironmentVariable) &&
                !string.IsNullOrWhiteSpace(v.InitialExpression))
            {
                result.AddError(
                    VariableDiagnosticCodes.ConflictingVariableDeclaration,
                    $"Variable '{v.Name}' cannot specify both 'environmentVariable' and 'initialExpression'.",
                    options.SourcePath);
                continue;
            }

            // Validate environment variable reference (explicit or inline "$env:...")
            string? boundEnv = v.EnvironmentVariable;
            bool isInlineEnv = false;
            if (string.IsNullOrWhiteSpace(boundEnv) && v.DefaultValue is string defStr)
            {
                if (VariableTypeHelper.TryExtractInlineEnvironmentReference(defStr, out string inlineEnv))
                {
                    boundEnv = inlineEnv;
                    isInlineEnv = true;
                }
                else if (VariableTypeHelper.StartsWithEnvironmentPrefix(defStr))
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                        $"Variable '{v.Name}' contains a malformed inline environment variable reference.",
                        options.SourcePath);
                    continue;
                }
            }

            if (v.EnvironmentVariable is not null && string.IsNullOrWhiteSpace(v.EnvironmentVariable))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                    $"Variable '{v.Name}' specifies an empty 'environmentVariable' reference.",
                    options.SourcePath);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(boundEnv))
            {
                if (!VariableTypeHelper.IsValidIdentifier(boundEnv))
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                        $"Variable '{v.Name}' references an invalid environment variable identifier '{boundEnv}'.",
                        options.SourcePath);
                    continue;
                }

                if (options.RequireDeclaredEnvironmentVariables && !declaredEnvVars.ContainsKey(boundEnv))
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidEnvironmentVariableReference,
                        $"Variable '{v.Name}' references environment variable '{boundEnv}', which is not declared in the manifest 'environment' section.",
                        options.SourcePath);
                    continue;
                }

                if (declaredEnvVars.TryGetValue(boundEnv, out var envDecl) && envDecl.DefaultValue is not null)
                {
                    if (!EnvironmentValueConverter.TryConvertStringValue(
                            boundEnv,
                            envDecl.DefaultValue,
                            varType,
                            out _,
                            out var convDiag,
                            isRequired: v.Required,
                            rawDeclaredType: v.Type,
                            targetPath: options.SourcePath) && convDiag is not null)
                    {
                        result.AddDiagnostic(convDiag);
                    }
                }
            }

            // Validate DefaultValue compatibility when provided (and not an inline $env: token)
            if ((!isInlineEnv && v.DefaultValue is not null) || v.HasExplicitNullDefault)
            {
                if (!VariableTypeHelper.TryValidateAndNormalizeValue(v.DefaultValue, varType, out _, out var valErr, v.Type))
                {
                    result.AddError(
                        VariableDiagnosticCodes.IncompatibleInitialValue,
                        $"Variable '{v.Name}' defaultValue is incompatible with declared type '{varType.ToCanonicalString()}': {valErr}",
                        options.SourcePath);
                }
            }

            // ReadOnly variable must have an initialization source
            if (v.ReadOnly &&
                v.DefaultValue is null &&
                !v.HasExplicitNullDefault &&
                string.IsNullOrWhiteSpace(boundEnv) &&
                string.IsNullOrWhiteSpace(v.InitialExpression))
            {
                result.AddError(
                    VariableDiagnosticCodes.MissingRequiredVariableValue,
                    $"Read-only variable '{v.Name}' must specify a 'defaultValue', 'environmentVariable', or 'initialExpression'.",
                    options.SourcePath);
            }

            registry.RegisterVariable(v.Name, varType);
            validDeclarations.Add((v, varType, resolvedScope));
        }

        // Validate InitialExpressions and circular dependencies across variables
        ValidateInitialExpressions(validDeclarations, registry, options.SourcePath, result);
    }

    /// <summary>
    /// Validates variable declarations, references, assignments, and loop scopes within an <see cref="AutomationGraphDocument"/>.
    /// </summary>
    public static PackageValidationResult ValidateGraphVariables(
        AutomationGraphDocument graph,
        AutomationManifest? manifest = null,
        AutomationTypeRegistry? typeRegistry = null,
        bool requireDeclaredVariables = true,
        string sourcePath = "automation/graph.json")
    {
        ArgumentNullException.ThrowIfNull(graph);
        var result = new PackageValidationResult();
        ValidateGraphVariablesInto(graph, result, manifest, typeRegistry, requireDeclaredVariables, sourcePath);
        return result;
    }

    /// <summary>
    /// Validates variable declarations, references, assignments, and loop scopes within an <see cref="AutomationGraphDocument"/>
    /// into an existing <see cref="PackageValidationResult"/>.
    /// </summary>
    public static void ValidateGraphVariablesInto(
        AutomationGraphDocument graph,
        PackageValidationResult result,
        AutomationManifest? manifest = null,
        AutomationTypeRegistry? typeRegistry = null,
        bool requireDeclaredVariables = false,
        string sourcePath = "automation/graph.json")
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(result);

        var registry = typeRegistry ?? new AutomationTypeRegistry();
        var declaredVars = new Dictionary<string, (AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)>(
            StringComparer.OrdinalIgnoreCase);

        // 1. Register manifest environment & package variables if provided
        if (manifest is not null)
        {
            if (manifest.Environment is not null)
            {
                foreach (var env in manifest.Environment)
                {
                    if (env is not null && VariableTypeHelper.IsValidIdentifier(env.Name) && env.TryResolveTypeDescriptor(out var envType))
                    {
                        var syntheticDecl = new AutomationVariableDeclaration
                        {
                            Name = env.Name,
                            Type = env.Type ?? "string",
                            Scope = VariableScopes.Environment,
                            ReadOnly = true,
                            Required = env.Required,
                            DefaultValue = env.DefaultValue
                        };
                        declaredVars[env.Name] = (syntheticDecl, envType, VariableScope.Environment);
                        registry.RegisterVariable(env.Name, envType);
                    }
                }
            }

            if (manifest.Variables is not null)
            {
                foreach (var pkgVar in manifest.Variables)
                {
                    if (pkgVar is not null && VariableTypeHelper.IsValidIdentifier(pkgVar.Name) && pkgVar.TryResolveTypeDescriptor(out var pkgType))
                    {
                        declaredVars[pkgVar.Name] = (pkgVar, pkgType, VariableScope.Package);
                        registry.RegisterVariable(pkgVar.Name, pkgType);
                    }
                }
            }
        }

        // 2. Validate workflow-scoped graph.Variables if present
        if (graph.Variables is not null)
        {
            ValidateVariableDeclarationsInto(
                graph.Variables,
                result,
                new VariableValidationOptions
                {
                    ContainerScope = VariableScope.Workflow,
                    SourcePath = sourcePath,
                    TypeRegistry = registry,
                    OuterPackageVariables = manifest?.Variables,
                    DeclaredEnvironmentVariables = manifest?.Environment,
                    RequireDeclaredEnvironmentVariables = manifest is not null
                });

            foreach (var wfVar in graph.Variables)
            {
                if (wfVar is not null && VariableTypeHelper.IsValidIdentifier(wfVar.Name) && wfVar.TryResolveTypeDescriptor(out var wfType))
                {
                    wfVar.TryResolveScope(VariableScope.Workflow, out var wfScope);
                    declaredVars[wfVar.Name] = (wfVar, wfType, wfScope);
                    registry.RegisterVariable(wfVar.Name, wfType);
                }
            }
        }

        if (graph.Nodes is null || graph.Nodes.Count == 0)
        {
            return;
        }

        // 3. Map loop nodes and their body subgraphs to enforce Local iteration variable scope boundaries
        var loopVariablesByLoopNode = new Dictionary<string, Dictionary<string, AutomationTypeDescriptor>>(StringComparer.OrdinalIgnoreCase);
        var loopBodyNodesByLoopNode = BuildGraphLoopBodyMembership(graph);
        var allLoopOnlyVariableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in graph.Nodes)
        {
            if (node is null || !string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase) || node.ControlFlow is null)
            {
                continue;
            }

            var loopVars = new Dictionary<string, AutomationTypeDescriptor>(StringComparer.OrdinalIgnoreCase);
            var cf = node.ControlFlow;

            AutomationTypeDescriptor itemType = AutomationTypeDescriptor.Object;
            if (!string.IsNullOrWhiteSpace(cf.Collection) &&
                registry.TryGetVariableType(cf.Collection, out var colType) &&
                colType?.Kind == AutomationTypeKind.Collection &&
                colType.ElementType is not null)
            {
                itemType = colType.ElementType;
            }

            if (!string.IsNullOrWhiteSpace(cf.ItemVariable))
            {
                if (!VariableTypeHelper.IsValidIdentifier(cf.ItemVariable))
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidVariableIdentifier,
                        $"Loop node '{node.Id}' declares an invalid itemVariable identifier '{cf.ItemVariable}'.",
                        node.Id);
                }
                else
                {
                    loopVars[cf.ItemVariable] = itemType;
                    if (!declaredVars.ContainsKey(cf.ItemVariable))
                    {
                        allLoopOnlyVariableNames.Add(cf.ItemVariable);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(cf.IndexVariable))
            {
                if (!VariableTypeHelper.IsValidIdentifier(cf.IndexVariable))
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidVariableIdentifier,
                        $"Loop node '{node.Id}' declares an invalid indexVariable identifier '{cf.IndexVariable}'.",
                        node.Id);
                }
                else if (loopVars.ContainsKey(cf.IndexVariable))
                {
                    result.AddError(
                        VariableDiagnosticCodes.DuplicateVariableInScope,
                        $"Loop node '{node.Id}' declares identical itemVariable and indexVariable '{cf.IndexVariable}'.",
                        node.Id);
                }
                else
                {
                    loopVars[cf.IndexVariable] = AutomationTypeDescriptor.Integer;
                    if (!declaredVars.ContainsKey(cf.IndexVariable))
                    {
                        allLoopOnlyVariableNames.Add(cf.IndexVariable);
                    }
                }
            }

            loopVariablesByLoopNode[node.Id] = loopVars;
        }

        // 4. Validate variableRead and variableWrite nodes
        foreach (var node in graph.Nodes)
        {
            if (node is null || node.Variable is null)
            {
                continue;
            }

            bool isRead = string.Equals(node.Kind, GraphNodeKinds.VariableRead, StringComparison.OrdinalIgnoreCase);
            bool isWrite = string.Equals(node.Kind, GraphNodeKinds.VariableWrite, StringComparison.OrdinalIgnoreCase);
            if (!isRead && !isWrite)
            {
                continue;
            }

            string varName = node.Variable.VariableName;
            if (string.IsNullOrWhiteSpace(varName))
            {
                continue; // Handled by structural graph validator
            }

            if (!VariableTypeHelper.IsValidIdentifier(varName))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableIdentifier,
                    $"Graph node '{node.Id}' references an invalid variable identifier '{varName}'.",
                    node.Id);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(node.Variable.Scope) &&
                !VariableScopes.TryParse(node.Variable.Scope, VariableScope.Package, out _))
            {
                result.AddError(
                    VariableDiagnosticCodes.InvalidVariableScope,
                    $"Graph node '{node.Id}' specifies an invalid variable scope '{node.Variable.Scope}'.",
                    node.Id);
            }

            bool inLoopScope = TryResolveGraphNodeLoopVariable(
                node.Id,
                varName,
                loopVariablesByLoopNode,
                loopBodyNodesByLoopNode,
                out var loopVarType);

            if (!inLoopScope && allLoopOnlyVariableNames.Contains(varName) && !declaredVars.ContainsKey(varName))
            {
                result.AddError(
                    VariableDiagnosticCodes.InaccessibleVariableScope,
                    $"Graph node '{node.Id}' references loop-scoped variable '{varName}' outside the loop body where it is active.",
                    node.Id);
                continue;
            }

            if (declaredVars.TryGetValue(varName, out var declaredEntry))
            {
                if (isWrite && (declaredEntry.Decl.ReadOnly || declaredEntry.Scope == VariableScope.Environment))
                {
                    result.AddError(
                        VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                        $"VariableWrite node '{node.Id}' cannot write to variable '{varName}' because it is read-only.",
                        node.Id);
                }

                if (isWrite && !string.IsNullOrWhiteSpace(node.Variable.Expression))
                {
                    var exprCheck = ExpressionTypeChecker.Validate(
                        node.Variable.Expression,
                        new ExpressionValidationOptions
                        {
                            TypeRegistry = registry,
                            ExpectedResultType = declaredEntry.Type,
                            RequireDeclaredVariables = requireDeclaredVariables,
                            TargetPath = $"{node.Id}.variable.expression"
                        });

                    if (!exprCheck.IsValid)
                    {
                        foreach (var d in exprCheck.Diagnostics)
                        {
                            result.AddDiagnostic(d);
                        }
                        result.AddError(
                            VariableDiagnosticCodes.IncompatibleVariableAssignment,
                            $"VariableWrite node '{node.Id}' expression '{node.Variable.Expression}' is invalid or incompatible with variable '{varName}' of type '{declaredEntry.Type.ToCanonicalString()}'.",
                            node.Id);
                    }
                }
                else if (isWrite && node.Variable.Value is not null)
                {
                    if (!VariableTypeHelper.TryValidateAndNormalizeValue(
                            node.Variable.Value,
                            declaredEntry.Type,
                            out _,
                            out var valErr,
                            declaredEntry.Decl.Type))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.IncompatibleVariableAssignment,
                            $"VariableWrite node '{node.Id}' literal value is incompatible with variable '{varName}' of type '{declaredEntry.Type.ToCanonicalString()}': {valErr}",
                            node.Id);
                    }
                }
            }
            else if (inLoopScope && loopVarType is not null)
            {
                if (isWrite)
                {
                    result.AddError(
                        VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                        $"VariableWrite node '{node.Id}' cannot overwrite loop iteration variable '{varName}'.",
                        node.Id);
                }
            }
            else if (requireDeclaredVariables && !registry.TryGetVariableType(varName, out _))
            {
                result.AddError(
                    VariableDiagnosticCodes.UnresolvedVariableReference,
                    $"Graph node '{node.Id}' references undeclared variable '{varName}'.",
                    node.Id);
            }
        }
    }

    /// <summary>
    /// Validates variable declarations, parameter references, output variable assignments, and loop scopes within an <see cref="AutomationScriptDocument"/>.
    /// </summary>
    public static PackageValidationResult ValidateScriptVariables(
        AutomationScriptDocument script,
        AutomationManifest? manifest = null,
        AutomationTypeRegistry? typeRegistry = null,
        bool requireDeclaredVariables = true,
        string sourcePath = "script.json",
        IReadOnlySet<string>? customAllowedAliases = null,
        bool emitLegacyScriptCodes = false)
    {
        ArgumentNullException.ThrowIfNull(script);
        var result = new PackageValidationResult();
        ValidateScriptVariablesInto(
            script,
            result,
            manifest,
            typeRegistry,
            requireDeclaredVariables,
            sourcePath,
            customAllowedAliases,
            emitLegacyScriptCodes);
        return result;
    }

    /// <summary>
    /// Validates variable declarations, parameter references, output variable assignments, and loop scopes within an <see cref="AutomationScriptDocument"/>
    /// into an existing <see cref="PackageValidationResult"/>.
    /// </summary>
    public static void ValidateScriptVariablesInto(
        AutomationScriptDocument script,
        PackageValidationResult result,
        AutomationManifest? manifest = null,
        AutomationTypeRegistry? typeRegistry = null,
        bool requireDeclaredVariables = false,
        string sourcePath = "script.json",
        IReadOnlySet<string>? customAllowedAliases = null,
        bool emitLegacyScriptCodes = false)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(result);

        var registry = typeRegistry ?? new AutomationTypeRegistry();
        var declaredVars = new Dictionary<string, (AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)>(
            StringComparer.OrdinalIgnoreCase);

        if (manifest is not null)
        {
            if (manifest.Environment is not null)
            {
                foreach (var env in manifest.Environment)
                {
                    if (env is not null && VariableTypeHelper.IsValidIdentifier(env.Name) && env.TryResolveTypeDescriptor(out var envType))
                    {
                        var syntheticDecl = new AutomationVariableDeclaration
                        {
                            Name = env.Name,
                            Type = env.Type ?? "string",
                            Scope = VariableScopes.Environment,
                            ReadOnly = true,
                            Required = env.Required,
                            DefaultValue = env.DefaultValue
                        };
                        declaredVars[env.Name] = (syntheticDecl, envType, VariableScope.Environment);
                        registry.RegisterVariable(env.Name, envType);
                    }
                }
            }

            if (manifest.Variables is not null)
            {
                foreach (var pkgVar in manifest.Variables)
                {
                    if (pkgVar is not null && VariableTypeHelper.IsValidIdentifier(pkgVar.Name) && pkgVar.TryResolveTypeDescriptor(out var pkgType, customAllowedAliases))
                    {
                        declaredVars[pkgVar.Name] = (pkgVar, pkgType, VariableScope.Package);
                        registry.RegisterVariable(pkgVar.Name, pkgType);
                    }
                }
            }
        }

        if (script.Variables is not null)
        {
            ValidateVariableDeclarationsInto(
                script.Variables,
                result,
                new VariableValidationOptions
                {
                    ContainerScope = VariableScope.Workflow,
                    SourcePath = sourcePath,
                    TypeRegistry = registry,
                    OuterPackageVariables = manifest?.Variables,
                    DeclaredEnvironmentVariables = manifest?.Environment,
                    RequireDeclaredEnvironmentVariables = manifest is not null,
                    CustomAllowedTypeAliases = customAllowedAliases,
                    LegacyInvalidDeclarationCode = emitLegacyScriptCodes ? ScriptDiagnosticCodes.InvalidScriptVariable : null,
                    LegacyDuplicateDeclarationCode = emitLegacyScriptCodes ? ScriptDiagnosticCodes.DuplicateScriptVariable : null
                });

            foreach (var wfVar in script.Variables)
            {
                if (wfVar is not null && VariableTypeHelper.IsValidIdentifier(wfVar.Name) && wfVar.TryResolveTypeDescriptor(out var wfType, customAllowedAliases))
                {
                    wfVar.TryResolveScope(VariableScope.Workflow, out var wfScope);
                    declaredVars[wfVar.Name] = (wfVar, wfType, wfScope);
                    registry.RegisterVariable(wfVar.Name, wfType);
                }
            }
        }

        if (script.Nodes is null || script.Nodes.Count == 0)
        {
            return;
        }

        // Map loop body nodes and loop iteration variables
        var loopVariablesByLoopNode = new Dictionary<string, Dictionary<string, AutomationTypeDescriptor>>(StringComparer.OrdinalIgnoreCase);
        var loopBodyNodesByLoopNode = BuildScriptLoopBodyMembership(script);
        var allLoopOnlyVariableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in script.Nodes)
        {
            if (node is null)
            {
                continue;
            }

            if (node.Outputs is not null)
            {
                foreach (var output in node.Outputs)
                {
                    if (output is not null &&
                        !string.IsNullOrWhiteSpace(output.Name) &&
                        !string.IsNullOrWhiteSpace(output.Type) &&
                        VariableTypeHelper.TryResolveVariableType(output.Type, out var outType, customAllowedAliases))
                    {
                        registry.RegisterNodeOutput(node.Id, output.Name, outType);
                    }
                }
            }

            if (string.Equals(node.Kind, ScriptNodeKinds.Loop, StringComparison.OrdinalIgnoreCase) && node.ControlFlow is not null)
            {
                var loopVars = new Dictionary<string, AutomationTypeDescriptor>(StringComparer.OrdinalIgnoreCase);
                var cf = node.ControlFlow;

                AutomationTypeDescriptor itemType = AutomationTypeDescriptor.Object;
                if (!string.IsNullOrWhiteSpace(cf.Collection) &&
                    registry.TryGetVariableType(cf.Collection, out var colType) &&
                    colType?.Kind == AutomationTypeKind.Collection &&
                    colType.ElementType is not null)
                {
                    itemType = colType.ElementType;
                }

                if (!string.IsNullOrWhiteSpace(cf.ItemVariable))
                {
                    if (!VariableTypeHelper.IsValidIdentifier(cf.ItemVariable))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.InvalidVariableIdentifier,
                            $"Loop node '{node.Id}' declares an invalid itemVariable identifier '{cf.ItemVariable}'.",
                            node.Id);
                    }
                    else
                    {
                        loopVars[cf.ItemVariable] = itemType;
                        if (!declaredVars.ContainsKey(cf.ItemVariable))
                        {
                            allLoopOnlyVariableNames.Add(cf.ItemVariable);
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(cf.IndexVariable))
                {
                    if (!VariableTypeHelper.IsValidIdentifier(cf.IndexVariable))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.InvalidVariableIdentifier,
                            $"Loop node '{node.Id}' declares an invalid indexVariable identifier '{cf.IndexVariable}'.",
                            node.Id);
                    }
                    else if (loopVars.ContainsKey(cf.IndexVariable))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.DuplicateVariableInScope,
                            $"Loop node '{node.Id}' declares identical itemVariable and indexVariable '{cf.IndexVariable}'.",
                            node.Id);
                    }
                    else
                    {
                        loopVars[cf.IndexVariable] = AutomationTypeDescriptor.Integer;
                        if (!declaredVars.ContainsKey(cf.IndexVariable))
                        {
                            allLoopOnlyVariableNames.Add(cf.IndexVariable);
                        }
                    }
                }

                loopVariablesByLoopNode[node.Id] = loopVars;
            }
        }

        // Validate node parameter variable references and output variable assignments
        foreach (var node in script.Nodes)
        {
            if (node is null)
            {
                continue;
            }

            if (node.Parameters is not null)
            {
                foreach (var (paramName, paramVal) in node.Parameters)
                {
                    if (paramVal is null)
                    {
                        continue;
                    }

                    if (paramVal.IsVariableReference)
                    {
                        string varName = paramVal.Variable!;
                        if (!VariableTypeHelper.IsValidIdentifier(varName))
                        {
                            result.AddError(
                                VariableDiagnosticCodes.InvalidVariableIdentifier,
                                $"Parameter '{paramName}' on node '{node.Id}' references an invalid variable identifier '{varName}'.",
                                node.Id);
                            continue;
                        }

                        bool inLoop = TryResolveGraphNodeLoopVariable(
                            node.Id,
                            varName,
                            loopVariablesByLoopNode,
                            loopBodyNodesByLoopNode,
                            out _);

                        if (!inLoop && allLoopOnlyVariableNames.Contains(varName) && !declaredVars.ContainsKey(varName))
                        {
                            result.AddError(
                                VariableDiagnosticCodes.InaccessibleVariableScope,
                                $"Parameter '{paramName}' on node '{node.Id}' references loop-scoped variable '{varName}' outside the loop body.",
                                node.Id);
                            continue;
                        }

                        if (!inLoop &&
                            !declaredVars.ContainsKey(varName) &&
                            !registry.TryGetVariableType(varName, out _) &&
                            requireDeclaredVariables)
                        {
                            result.AddError(
                                VariableDiagnosticCodes.UnresolvedVariableReference,
                                $"Parameter '{paramName}' on node '{node.Id}' references undeclared variable '{varName}'.",
                                node.Id);
                        }
                    }
                }
            }

            if (node.Outputs is not null)
            {
                foreach (var output in node.Outputs)
                {
                    if (output is null || string.IsNullOrWhiteSpace(output.AssignToVariable))
                    {
                        continue;
                    }

                    string targetVar = output.AssignToVariable!;
                    if (!VariableTypeHelper.IsValidIdentifier(targetVar))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.InvalidVariableIdentifier,
                            $"Output '{output.Name}' on node '{node.Id}' assigns to an invalid variable identifier '{targetVar}'.",
                            node.Id);
                        continue;
                    }

                    bool inLoop = TryResolveGraphNodeLoopVariable(
                        node.Id,
                        targetVar,
                        loopVariablesByLoopNode,
                        loopBodyNodesByLoopNode,
                        out _);

                    if (inLoop && !declaredVars.ContainsKey(targetVar))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                            $"Output '{output.Name}' on node '{node.Id}' cannot overwrite loop iteration variable '{targetVar}'.",
                            node.Id);
                        continue;
                    }

                    if (!inLoop && allLoopOnlyVariableNames.Contains(targetVar) && !declaredVars.ContainsKey(targetVar))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.InaccessibleVariableScope,
                            $"Output '{output.Name}' on node '{node.Id}' assigns to loop-scoped variable '{targetVar}' outside the loop body.",
                            node.Id);
                        continue;
                    }

                    if (declaredVars.TryGetValue(targetVar, out var targetEntry))
                    {
                        if (targetEntry.Decl.ReadOnly || targetEntry.Scope == VariableScope.Environment)
                        {
                            result.AddError(
                                VariableDiagnosticCodes.ReadOnlyVariableAssignment,
                                $"Output '{output.Name}' on node '{node.Id}' cannot assign to variable '{targetVar}' because it is read-only.",
                                node.Id);
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(output.Type) &&
                            VariableTypeHelper.TryResolveVariableType(output.Type, out var outType, customAllowedAliases))
                        {
                            var compat = AutomationTypeCompatibility.Evaluate(outType, targetEntry.Type);
                            if (!compat.IsAssignable)
                            {
                                result.AddError(
                                    VariableDiagnosticCodes.IncompatibleVariableAssignment,
                                    $"Output '{output.Name}' of type '{outType.ToCanonicalString()}' on node '{node.Id}' cannot be assigned to variable '{targetVar}' of type '{targetEntry.Type.ToCanonicalString()}': {compat.Message}",
                                    node.Id);
                            }
                        }
                    }
                    else if (requireDeclaredVariables && !registry.TryGetVariableType(targetVar, out _))
                    {
                        result.AddError(
                            VariableDiagnosticCodes.UnresolvedVariableReference,
                            $"Output '{output.Name}' on node '{node.Id}' assigns to undeclared variable '{targetVar}'.",
                            node.Id);
                    }
                }
            }
        }
    }

    // -----------------------------------------------------------------
    // Private Helpers
    // -----------------------------------------------------------------

    private static void ValidateInitialExpressions(
        List<(AutomationVariableDeclaration Decl, AutomationTypeDescriptor Type, VariableScope Scope)> declarations,
        AutomationTypeRegistry registry,
        string sourcePath,
        PackageValidationResult result)
    {
        if (declarations.All(d => string.IsNullOrWhiteSpace(d.Decl.InitialExpression)))
        {
            return;
        }

        var byName = declarations.ToDictionary(d => d.Decl.Name, StringComparer.OrdinalIgnoreCase);
        var dependencies = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (decl, varType, _) in declarations)
        {
            var deps = new List<string>();
            if (!string.IsNullOrWhiteSpace(decl.InitialExpression))
            {
                var check = ExpressionTypeChecker.Validate(
                    decl.InitialExpression,
                    new ExpressionValidationOptions
                    {
                        TypeRegistry = registry,
                        ExpectedResultType = varType,
                        RequireDeclaredVariables = true,
                        TargetPath = $"{sourcePath}:{decl.Name}"
                    });

                if (!check.IsValid)
                {
                    result.AddError(
                        VariableDiagnosticCodes.InvalidInitialExpression,
                        $"Variable '{decl.Name}' has an invalid initialExpression '{decl.InitialExpression}': {check.Diagnostics.FirstOrDefault()?.Message}",
                        sourcePath);
                    foreach (var d in check.Diagnostics)
                    {
                        result.AddDiagnostic(d);
                    }
                }

                if (ExpressionParser.TryParse(decl.InitialExpression, out var ast, out _) && ast is not null)
                {
                    foreach (string refVar in AutomationVariableStore.ExtractReferencedVariableNames(ast))
                    {
                        if (byName.ContainsKey(refVar))
                        {
                            deps.Add(refVar);
                        }
                    }
                }
            }

            dependencies[decl.Name] = deps;
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (decl, _, _) in declarations)
        {
            DetectCycle(decl.Name);
        }

        void DetectCycle(string current)
        {
            if (visited.Contains(current))
            {
                return;
            }

            if (!visiting.Add(current))
            {
                result.AddError(
                    VariableDiagnosticCodes.CircularVariableInitialization,
                    $"Circular dependency detected in variable initialization expression for '{current}'.",
                    sourcePath);
                return;
            }

            if (dependencies.TryGetValue(current, out var deps))
            {
                foreach (string dep in deps)
                {
                    DetectCycle(dep);
                }
            }

            visiting.Remove(current);
            visited.Add(current);
        }
    }

    private static Dictionary<string, HashSet<string>> BuildGraphLoopBodyMembership(AutomationGraphDocument graph)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (graph.Nodes is null)
        {
            return result;
        }

        var forwardEdges = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in graph.Nodes)
        {
            if (node is null || string.IsNullOrWhiteSpace(node.Id))
            {
                continue;
            }
            forwardEdges[node.Id] = [];
            if (node.ControlFlow is not null)
            {
                if (!string.IsNullOrWhiteSpace(node.ControlFlow.ThenNodeId)) forwardEdges[node.Id].Add(node.ControlFlow.ThenNodeId);
                if (!string.IsNullOrWhiteSpace(node.ControlFlow.ElseNodeId)) forwardEdges[node.Id].Add(node.ControlFlow.ElseNodeId);
            }
        }

        if (graph.Edges is not null)
        {
            foreach (var edge in graph.Edges)
            {
                if (edge is null || string.IsNullOrWhiteSpace(edge.SourceNodeId) || string.IsNullOrWhiteSpace(edge.TargetNodeId))
                {
                    continue;
                }
                if (string.Equals(edge.SourcePort, GraphPortNames.Completed, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!forwardEdges.TryGetValue(edge.SourceNodeId, out var list))
                {
                    list = [];
                    forwardEdges[edge.SourceNodeId] = list;
                }
                list.Add(edge.TargetNodeId);
            }
        }

        foreach (var node in graph.Nodes)
        {
            if (node is null || !string.Equals(node.Kind, GraphNodeKinds.Loop, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var bodyMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { node.Id };
            string? completedNodeId = node.ControlFlow?.CompletedNodeId;
            var queue = new Queue<string>();

            if (!string.IsNullOrWhiteSpace(node.ControlFlow?.BodyNodeId))
            {
                queue.Enqueue(node.ControlFlow.BodyNodeId);
            }

            if (graph.Edges is not null)
            {
                foreach (var edge in graph.Edges)
                {
                    if (string.Equals(edge.SourceNodeId, node.Id, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(edge.SourcePort, GraphPortNames.Body, StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(edge.TargetNodeId))
                    {
                        queue.Enqueue(edge.TargetNodeId);
                    }
                    else if (string.Equals(edge.SourceNodeId, node.Id, StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(edge.SourcePort, GraphPortNames.Completed, StringComparison.OrdinalIgnoreCase) &&
                             string.IsNullOrWhiteSpace(completedNodeId))
                    {
                        completedNodeId = edge.TargetNodeId;
                    }
                }
            }

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                if (!string.IsNullOrWhiteSpace(completedNodeId) &&
                    string.Equals(current, completedNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!bodyMembers.Add(current))
                {
                    continue;
                }

                if (forwardEdges.TryGetValue(current, out var nextNodes))
                {
                    foreach (string next in nextNodes)
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            result[node.Id] = bodyMembers;
        }

        return result;
    }

    private static Dictionary<string, HashSet<string>> BuildScriptLoopBodyMembership(AutomationScriptDocument script)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (script.Nodes is null)
        {
            return result;
        }

        var forwardEdges = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in script.Nodes)
        {
            if (node is null || string.IsNullOrWhiteSpace(node.Id))
            {
                continue;
            }

            var list = new List<string>();
            if (!string.IsNullOrWhiteSpace(node.Next))
            {
                list.Add(node.Next);
            }
            if (node.ControlFlow is not null)
            {
                if (!string.IsNullOrWhiteSpace(node.ControlFlow.ThenNodeId)) list.Add(node.ControlFlow.ThenNodeId);
                if (!string.IsNullOrWhiteSpace(node.ControlFlow.ElseNodeId)) list.Add(node.ControlFlow.ElseNodeId);
            }
            forwardEdges[node.Id] = list;
        }

        if (script.Transitions is not null)
        {
            foreach (var tr in script.Transitions)
            {
                if (tr is null || string.IsNullOrWhiteSpace(tr.FromNodeId) || string.IsNullOrWhiteSpace(tr.ToNodeId))
                {
                    continue;
                }
                if (string.Equals(tr.Port, GraphPortNames.Completed, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tr.Condition, GraphPortNames.Completed, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!forwardEdges.TryGetValue(tr.FromNodeId, out var list))
                {
                    list = [];
                    forwardEdges[tr.FromNodeId] = list;
                }
                list.Add(tr.ToNodeId);
            }
        }

        foreach (var node in script.Nodes)
        {
            if (node is null || !string.Equals(node.Kind, ScriptNodeKinds.Loop, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var bodyMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { node.Id };
            string? completedNodeId = node.ControlFlow?.CompletedNodeId;
            var queue = new Queue<string>();

            if (!string.IsNullOrWhiteSpace(node.ControlFlow?.BodyNodeId))
            {
                queue.Enqueue(node.ControlFlow.BodyNodeId);
            }

            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                if (!string.IsNullOrWhiteSpace(completedNodeId) &&
                    string.Equals(current, completedNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!bodyMembers.Add(current))
                {
                    continue;
                }

                if (forwardEdges.TryGetValue(current, out var nextNodes))
                {
                    foreach (string next in nextNodes)
                    {
                        queue.Enqueue(next);
                    }
                }
            }

            result[node.Id] = bodyMembers;
        }

        return result;
    }

    private static bool TryResolveGraphNodeLoopVariable(
        string nodeId,
        string variableName,
        Dictionary<string, Dictionary<string, AutomationTypeDescriptor>> loopVariablesByLoopNode,
        Dictionary<string, HashSet<string>> loopBodyNodesByLoopNode,
        out AutomationTypeDescriptor? loopVarType)
    {
        loopVarType = null;
        foreach (var (loopNodeId, bodySet) in loopBodyNodesByLoopNode)
        {
            if (bodySet.Contains(nodeId) &&
                loopVariablesByLoopNode.TryGetValue(loopNodeId, out var vars) &&
                vars.TryGetValue(variableName, out loopVarType))
            {
                return true;
            }
        }

        return false;
    }

    private static void EmitLegacyIfConfigured(PackageValidationResult result, string? legacyCode, string message, string targetPath)
    {
        if (!string.IsNullOrWhiteSpace(legacyCode))
        {
            result.AddError(legacyCode, message, targetPath);
        }
    }

    private static bool IsDefaultVariableTypeSet(IReadOnlySet<string> set) =>
        set.Count >= 11 &&
        set.Contains("string") &&
        set.Contains("int") &&
        set.Contains("object") &&
        set.Contains("array");
}
