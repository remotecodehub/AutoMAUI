namespace AutoSerialization;

/// <summary>
/// Default deterministic, in-memory implementation of <see cref="IExpressionEvaluationContext"/> (Issue #11).
/// Resolves variables, node outputs, and structured properties using explicit dictionaries without reflection.
/// </summary>
public sealed class ExpressionEvaluationContext : IExpressionEvaluationContext
{
    private readonly Dictionary<string, ExpressionValue> _variables = new(StringComparer.Ordinal);
    private readonly Dictionary<(string NodeId, string OutputName), ExpressionValue> _nodeOutputs = new();

    public IReadOnlyDictionary<string, ExpressionValue> Variables => _variables;

    public static ExpressionEvaluationContext Empty { get; } = new();

    /// <summary>
    /// Registers or updates a typed variable value in this evaluation context.
    /// </summary>
    public ExpressionEvaluationContext SetVariable(string variableName, ExpressionValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variableName);
        ArgumentNullException.ThrowIfNull(value);
        _variables[variableName] = value;
        return this;
    }

    /// <summary>
    /// Registers or updates a variable value in this evaluation context.
    /// </summary>
    public ExpressionEvaluationContext SetVariable(
        string variableName,
        object? value,
        AutomationTypeDescriptor? type = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variableName);
        _variables[variableName] = ExpressionValue.FromObject(value, type);
        return this;
    }

    /// <summary>
    /// Registers or updates a typed node output value in this evaluation context.
    /// </summary>
    public ExpressionEvaluationContext SetNodeOutput(string nodeId, string outputName, ExpressionValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName);
        ArgumentNullException.ThrowIfNull(value);
        _nodeOutputs[(nodeId, outputName)] = value;
        return this;
    }

    /// <summary>
    /// Registers or updates a node output value in this evaluation context.
    /// </summary>
    public ExpressionEvaluationContext SetNodeOutput(
        string nodeId,
        string outputName,
        object? value,
        AutomationTypeDescriptor? type = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nodeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputName);
        _nodeOutputs[(nodeId, outputName)] = ExpressionValue.FromObject(value, type);
        return this;
    }

    /// <inheritdoc />
    public bool TryResolveVariable(string variableName, out ExpressionValue value)
    {
        if (!string.IsNullOrWhiteSpace(variableName) && _variables.TryGetValue(variableName, out var found))
        {
            value = found;
            return true;
        }

        value = ExpressionValue.Null;
        return false;
    }

    /// <inheritdoc />
    public bool TryResolveNodeOutput(string nodeId, string outputName, out ExpressionValue value)
    {
        if (!string.IsNullOrWhiteSpace(nodeId) &&
            !string.IsNullOrWhiteSpace(outputName) &&
            _nodeOutputs.TryGetValue((nodeId, outputName), out var found))
        {
            value = found;
            return true;
        }

        // Also check if the node has a single primary output port ("output" or matching structured property)
        if (!string.IsNullOrWhiteSpace(nodeId) &&
            !string.IsNullOrWhiteSpace(outputName) &&
            _nodeOutputs.TryGetValue((nodeId, GraphPortNames.Output), out var defaultPortVal) &&
            defaultPortVal.Value is ExpressionStructuredValue structured &&
            structured.TryGetProperty(outputName, out var propVal))
        {
            value = propVal;
            return true;
        }

        value = ExpressionValue.Null;
        return false;
    }

    /// <inheritdoc />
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
}

