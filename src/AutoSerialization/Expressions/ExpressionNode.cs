namespace AutoSerialization;

/// <summary>
/// Base class for all nodes in the canonical, UI-independent, CLR-independent
/// AutoMAUI Expression Abstract Syntax Tree (Issue #11).
/// </summary>
public abstract record ExpressionNode
{
    /// <summary>
    /// Discriminator identifying the concrete AST node kind.
    /// </summary>
    public abstract ExpressionNodeKind Kind { get; }

    /// <summary>
    /// Formats this AST node into its canonical, deterministic textual representation.
    /// </summary>
    public string ToCanonicalString() => ExpressionSerializer.FormatCanonical(this);
}

/// <summary>
/// Represents a typed literal value (<c>string</c>, <c>int</c>, <c>long</c>, <c>double</c>, <c>bool</c>, or <c>null</c>).
/// </summary>
public sealed record LiteralExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.Literal;

    public object? Value { get; init; }

    public AutomationTypeDescriptor LiteralType { get; init; }

    public LiteralExpression(object? value, AutomationTypeDescriptor literalType)
    {
        LiteralType = literalType ?? throw new ArgumentNullException(nameof(literalType));
        Value = value;
    }

    public static LiteralExpression String(string value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)), AutomationTypeDescriptor.String);

    public static LiteralExpression Int(int value) =>
        new(value, AutomationTypeDescriptor.Integer);

    public static LiteralExpression Long(long value) =>
        new(value, AutomationTypeDescriptor.Long);

    public static LiteralExpression Double(double value) =>
        new(value, AutomationTypeDescriptor.Double);

    public static LiteralExpression Bool(bool value) =>
        new(value, AutomationTypeDescriptor.Boolean);

    public static LiteralExpression Null() =>
        new(null, AutomationTypeDescriptor.Null);

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents a symbolic reference to an automation variable by stable name
/// (e.g. <c>BatchSize</c>, <c>$BatchSize</c>, or <c>var.BatchSize</c>).
/// </summary>
public sealed record VariableReferenceExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.VariableReference;

    public string VariableName { get; init; }

    public VariableReferenceExpression(string variableName)
    {
        VariableName = variableName ?? throw new ArgumentNullException(nameof(variableName));
    }

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents a symbolic reference to an output port produced by a graph node
/// (e.g. <c>node.fetch_invoice.invoice</c>, <c>@fetch_invoice.invoice</c>, or <c>fetch_invoice::invoice</c>).
/// </summary>
public sealed record NodeOutputReferenceExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.NodeOutputReference;

    public string NodeId { get; init; }

    public string OutputName { get; init; }

    public NodeOutputReferenceExpression(string nodeId, string outputName)
    {
        NodeId = nodeId ?? throw new ArgumentNullException(nameof(nodeId));
        OutputName = outputName ?? throw new ArgumentNullException(nameof(outputName));
    }

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents accessing a named property on a target expression
/// (e.g. <c>Order.Customer.Country</c> or <c>node.fetch_invoice.invoice.Total</c>).
/// </summary>
public sealed record PropertyAccessExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.PropertyAccess;

    public ExpressionNode Target { get; init; }

    public string PropertyName { get; init; }

    public PropertyAccessExpression(ExpressionNode target, string propertyName)
    {
        Target = target ?? throw new ArgumentNullException(nameof(target));
        PropertyName = propertyName ?? throw new ArgumentNullException(nameof(propertyName));
    }

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents a unary prefix operation (<c>!expr</c>, <c>-expr</c>, or <c>+expr</c>).
/// </summary>
public sealed record UnaryExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.Unary;

    public ExpressionUnaryOperator Operator { get; init; }

    public ExpressionNode Operand { get; init; }

    public UnaryExpression(ExpressionUnaryOperator @operator, ExpressionNode operand)
    {
        Operator = @operator;
        Operand = operand ?? throw new ArgumentNullException(nameof(operand));
    }

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents a binary infix operation (<c>left op right</c>).
/// </summary>
public sealed record BinaryExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.Binary;

    public ExpressionBinaryOperator Operator { get; init; }

    public ExpressionNode Left { get; init; }

    public ExpressionNode Right { get; init; }

    public BinaryExpression(ExpressionBinaryOperator @operator, ExpressionNode left, ExpressionNode right)
    {
        Operator = @operator;
        Left = left ?? throw new ArgumentNullException(nameof(left));
        Right = right ?? throw new ArgumentNullException(nameof(right));
    }

    public override string ToString() => ToCanonicalString();
}

/// <summary>
/// Represents an explicit parenthesized grouping expression (<c>(inner)</c>).
/// </summary>
public sealed record GroupExpression : ExpressionNode
{
    public override ExpressionNodeKind Kind => ExpressionNodeKind.Group;

    public ExpressionNode InnerExpression { get; init; }

    public GroupExpression(ExpressionNode innerExpression)
    {
        InnerExpression = innerExpression ?? throw new ArgumentNullException(nameof(innerExpression));
    }

    public override string ToString() => ToCanonicalString();
}
