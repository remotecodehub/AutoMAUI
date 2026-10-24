namespace AutoSerialization;

/// <summary>
/// Represents an input parameter value for an automation script node.
/// Can be a literal constant, a reference to another node's output, a variable reference,
/// a secret reference, an asset reference, or a minimal expression structure.
/// </summary>
public sealed record ScriptParameterValue
{
    /// <summary>
    /// Constant literal value (e.g. string, number, boolean, array, object).
    /// </summary>
    public object? Value { get; init; }

    /// <summary>
    /// Identifier of the upstream node supplying the value.
    /// </summary>
    public string? NodeId { get; init; }

    /// <summary>
    /// Output port/property name on the upstream node.
    /// </summary>
    public string? Output { get; init; }

    /// <summary>
    /// Name of the automation variable providing the value.
    /// </summary>
    public string? Variable { get; init; }

    /// <summary>
    /// Name of the secret declaration providing the value at runtime.
    /// Note: never stores secret values, only the secret identifier.
    /// </summary>
    public string? Secret { get; init; }

    /// <summary>
    /// Name or relative path of the asset providing the value.
    /// </summary>
    public string? Asset { get; init; }

    /// <summary>
    /// Expression string for dynamic computation (minimal representation for Issue #11).
    /// </summary>
    public string? Expression { get; init; }

    /// <summary>
    /// Gets whether this parameter value references another node's output.
    /// </summary>
    public bool IsNodeOutputReference => !string.IsNullOrEmpty(NodeId);

    /// <summary>
    /// Gets whether this parameter value references a variable.
    /// </summary>
    public bool IsVariableReference => !string.IsNullOrEmpty(Variable);

    /// <summary>
    /// Gets whether this parameter value references a secret.
    /// </summary>
    public bool IsSecretReference => !string.IsNullOrEmpty(Secret);

    /// <summary>
    /// Gets whether this parameter value references an asset.
    /// </summary>
    public bool IsAssetReference => !string.IsNullOrEmpty(Asset);

    /// <summary>
    /// Gets whether this parameter value represents an expression.
    /// </summary>
    public bool IsExpression => !string.IsNullOrEmpty(Expression);

    /// <summary>
    /// Gets whether this parameter is a constant literal value.
    /// </summary>
    public bool IsLiteral => !IsNodeOutputReference && !IsVariableReference && !IsSecretReference && !IsAssetReference && !IsExpression;

    /// <summary>
    /// Creates a parameter value from a literal constant.
    /// </summary>
    public static ScriptParameterValue FromLiteral(object? value) => new() { Value = value };

    /// <summary>
    /// Creates a parameter value referencing another node's output.
    /// </summary>
    public static ScriptParameterValue FromNodeOutput(string nodeId, string? output = null) =>
        new() { NodeId = nodeId, Output = output };

    /// <summary>
    /// Creates a parameter value referencing an automation variable.
    /// </summary>
    public static ScriptParameterValue FromVariable(string variable) => new() { Variable = variable };

    /// <summary>
    /// Creates a parameter value referencing a declared secret.
    /// </summary>
    public static ScriptParameterValue FromSecret(string secret) => new() { Secret = secret };

    /// <summary>
    /// Creates a parameter value referencing a declared asset.
    /// </summary>
    public static ScriptParameterValue FromAsset(string asset) => new() { Asset = asset };

    /// <summary>
    /// Creates a parameter value representing an expression.
    /// </summary>
    public static ScriptParameterValue FromExpression(string expression) => new() { Expression = expression };
}

