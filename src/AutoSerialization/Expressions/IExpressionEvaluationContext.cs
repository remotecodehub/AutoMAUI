namespace AutoSerialization;

/// <summary>
/// Represents a typed runtime value within the AutoMAUI expression evaluator (Issue #11).
/// Purely data-backed and independent of CLR reflection.
/// </summary>
public sealed record ExpressionValue
{
    public object? Value { get; init; }

    public AutomationTypeDescriptor Type { get; init; }

    public bool IsNull => Value is null || Type.Kind == AutomationTypeKind.Null;

    public ExpressionValue(object? value, AutomationTypeDescriptor type)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
        Value = value;
    }

    public static ExpressionValue Null { get; } = new(null, AutomationTypeDescriptor.Null);

    public static ExpressionValue FromString(string? value) =>
        value is null
            ? new ExpressionValue(null, AutomationTypeDescriptor.NullableString)
            : new ExpressionValue(value, AutomationTypeDescriptor.String);

    public static ExpressionValue FromInt(int value) =>
        new(value, AutomationTypeDescriptor.Integer);

    public static ExpressionValue FromLong(long value) =>
        new(value, AutomationTypeDescriptor.Long);

    public static ExpressionValue FromDouble(double value) =>
        new(value, AutomationTypeDescriptor.Double);

    public static ExpressionValue FromBool(bool value) =>
        new(value, AutomationTypeDescriptor.Boolean);

    public static ExpressionValue FromDateTime(DateTimeOffset value) =>
        new(value, AutomationTypeDescriptor.DateTime);

    public static ExpressionValue FromStructured(ExpressionStructuredValue? value, AutomationTypeDescriptor? nullableType = null) =>
        value is null
            ? new ExpressionValue(null, nullableType ?? AutomationTypeDescriptor.Null)
            : new ExpressionValue(value, value.Type);

    public static ExpressionValue FromCollection(
        IReadOnlyList<ExpressionValue> elements,
        AutomationTypeDescriptor elementType)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(elementType);
        return new ExpressionValue(elements, AutomationTypeDescriptor.CollectionOf(elementType));
    }

    public static ExpressionValue FromObject(object? rawValue, AutomationTypeDescriptor? explicitType = null)
    {
        if (rawValue is ExpressionValue existing)
        {
            return explicitType is not null
                ? new ExpressionValue(existing.Value, explicitType)
                : existing;
        }

        if (rawValue is null)
        {
            return explicitType is not null
                ? new ExpressionValue(null, explicitType.WithNullability(true))
                : Null;
        }

        return rawValue switch
        {
            string s => new ExpressionValue(s, explicitType ?? AutomationTypeDescriptor.String),
            int i => new ExpressionValue(i, explicitType ?? AutomationTypeDescriptor.Integer),
            long l => new ExpressionValue(l, explicitType ?? AutomationTypeDescriptor.Long),
            double d => new ExpressionValue(d, explicitType ?? AutomationTypeDescriptor.Double),
            float f => new ExpressionValue((double)f, explicitType ?? AutomationTypeDescriptor.Double),
            decimal m => new ExpressionValue((double)m, explicitType ?? AutomationTypeDescriptor.Double),
            bool b => new ExpressionValue(b, explicitType ?? AutomationTypeDescriptor.Boolean),
            DateTimeOffset dto => new ExpressionValue(dto, explicitType ?? AutomationTypeDescriptor.DateTime),
            DateTime dt => new ExpressionValue(new DateTimeOffset(dt), explicitType ?? AutomationTypeDescriptor.DateTime),
            byte[] bytes => new ExpressionValue(bytes, explicitType ?? AutomationTypeDescriptor.Binary),
            ExpressionStructuredValue sv => new ExpressionValue(sv, explicitType ?? sv.Type),
            IReadOnlyDictionary<string, ExpressionValue> propMap => new ExpressionValue(
                new ExpressionStructuredValue(
                    explicitType ?? AutomationTypeDescriptor.Structured("runtime", "Object"),
                    propMap),
                explicitType ?? AutomationTypeDescriptor.Structured("runtime", "Object")),
            IReadOnlyDictionary<string, object?> rawMap => new ExpressionValue(
                ExpressionStructuredValue.FromDictionary(
                    explicitType ?? AutomationTypeDescriptor.Structured("runtime", "Object"),
                    rawMap),
                explicitType ?? AutomationTypeDescriptor.Structured("runtime", "Object")),
            _ => new ExpressionValue(rawValue, explicitType ?? AutomationTypeDescriptor.Object)
        };
    }
}

/// <summary>
/// Represents a structured (service/domain) value as an explicit property dictionary without CLR reflection.
/// </summary>
public sealed class ExpressionStructuredValue
{
    private readonly Dictionary<string, ExpressionValue> _properties;

    public AutomationTypeDescriptor Type { get; }

    public IReadOnlyDictionary<string, ExpressionValue> Properties => _properties;

    public ExpressionStructuredValue(
        AutomationTypeDescriptor type,
        IEnumerable<KeyValuePair<string, ExpressionValue>>? properties = null)
    {
        Type = type ?? throw new ArgumentNullException(nameof(type));
        _properties = new Dictionary<string, ExpressionValue>(StringComparer.Ordinal);
        if (properties is not null)
        {
            foreach (var kvp in properties)
            {
                _properties[kvp.Key] = kvp.Value;
            }
        }
    }

    public ExpressionStructuredValue(
        string serviceId,
        string typeName,
        IEnumerable<KeyValuePair<string, ExpressionValue>>? properties = null,
        string? schemaVersion = null)
        : this(AutomationTypeDescriptor.Structured(serviceId, typeName, isNullable: false, schemaVersion), properties)
    {
    }

    public ExpressionStructuredValue SetProperty(string propertyName, ExpressionValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        ArgumentNullException.ThrowIfNull(value);
        _properties[propertyName] = value;
        return this;
    }

    public ExpressionStructuredValue SetProperty(string propertyName, object? value, AutomationTypeDescriptor? type = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        _properties[propertyName] = ExpressionValue.FromObject(value, type);
        return this;
    }

    public bool TryGetProperty(string propertyName, out ExpressionValue value)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            value = ExpressionValue.Null;
            return false;
        }

        if (_properties.TryGetValue(propertyName, out var found))
        {
            value = found;
            return true;
        }

        value = ExpressionValue.Null;
        return false;
    }

    public static ExpressionStructuredValue FromDictionary(
        AutomationTypeDescriptor type,
        IReadOnlyDictionary<string, object?> properties)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(properties);

        var structured = new ExpressionStructuredValue(type);
        foreach (var kvp in properties)
        {
            structured.SetProperty(kvp.Key, kvp.Value);
        }

        return structured;
    }
}

/// <summary>
/// Platform-independent contract for resolving variables, node outputs, and structured properties
/// during deterministic expression evaluation (Issue #11).
/// </summary>
public interface IExpressionEvaluationContext
{
    /// <summary>
    /// Attempts to resolve the value of a named automation variable.
    /// </summary>
    bool TryResolveVariable(string variableName, out ExpressionValue value);

    /// <summary>
    /// Attempts to resolve the value of an output port produced by a graph node.
    /// </summary>
    bool TryResolveNodeOutput(string nodeId, string outputName, out ExpressionValue value);

    /// <summary>
    /// Attempts to resolve a named property on a structured target value.
    /// </summary>
    bool TryResolveProperty(ExpressionValue targetValue, string propertyName, out ExpressionValue value);
}
