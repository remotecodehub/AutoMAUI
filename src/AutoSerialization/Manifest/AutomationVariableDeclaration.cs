using System.Text.Json.Serialization;

namespace AutoSerialization;

/// <summary>
/// Declares a typed automation variable with its scope, mutability, initial/default value,
/// optional environment variable binding, or initial expression (Issue #2 &amp; Issue #4).
/// </summary>
public sealed record AutomationVariableDeclaration
{
    /// <summary>
    /// Variable identifier (e.g., "BatchSize", "OutputDirectory").
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// Canonical automation type descriptor string (e.g., "string", "int", "int?", "bool", "double", "string[]", "service/Acme/Order").
    /// Defaults to "string".
    /// </summary>
    public string Type { get; init; } = "string";

    /// <summary>
    /// Optional literal default or initial value of the variable.
    /// </summary>
    public object? DefaultValue { get; init; }

    /// <summary>
    /// Optional human-readable description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Whether this variable requires an explicit value at initialization time if no default or fallback is available.
    /// </summary>
    public bool Required { get; init; }

    /// <summary>
    /// Optional explicit scope declaration ("package", "workflow", "script", "graph", "local").
    /// When null, inferred from the declaring document container.
    /// </summary>
    public string? Scope { get; init; }

    /// <summary>
    /// Whether this variable is read-only (immutable) after initialization.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// Optional name of an external environment variable from which this variable's initial value is resolved.
    /// </summary>
    public string? EnvironmentVariable { get; init; }

    /// <summary>
    /// Optional canonical expression string (Issue #11) evaluated during variable initialization.
    /// </summary>
    public string? InitialExpression { get; init; }

    /// <summary>
    /// Indicates whether <c>"defaultValue": null</c> was explicitly specified in serialized JSON or code.
    /// Used to validate nullability rules when <c>null</c> is explicitly assigned to a non-nullable variable.
    /// </summary>
    [JsonIgnore]
    public bool HasExplicitNullDefault { get; init; }

    /// <summary>
    /// Resolves the effective <see cref="VariableScope"/> for this declaration given its container scope.
    /// </summary>
    public bool TryResolveScope(VariableScope containerScope, out VariableScope resolvedScope) =>
        VariableScopes.TryParse(Scope, containerScope, out resolvedScope);

    /// <summary>
    /// Gets the deterministic <see cref="VariableLifetime"/> for this variable given its container scope.
    /// </summary>
    public VariableLifetime GetLifetime(VariableScope containerScope = VariableScope.Package) =>
        TryResolveScope(containerScope, out var scope)
            ? VariableScopes.GetLifetime(scope)
            : VariableScopes.GetLifetime(containerScope);

    /// <summary>
    /// Resolves the canonical <see cref="AutomationTypeDescriptor"/> for this variable declaration.
    /// </summary>
    public bool TryResolveTypeDescriptor(
        out AutomationTypeDescriptor descriptor,
        IReadOnlySet<string>? customAllowedAliases = null) =>
        VariableTypeHelper.TryResolveVariableType(Type, out descriptor, customAllowedAliases);
}
