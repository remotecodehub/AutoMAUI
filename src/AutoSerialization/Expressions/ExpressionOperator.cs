namespace AutoSerialization;

/// <summary>
/// Discriminates the concrete node kind within an <see cref="ExpressionNode"/> AST.
/// </summary>
public enum ExpressionNodeKind
{
    Literal = 0,
    VariableReference,
    NodeOutputReference,
    PropertyAccess,
    Unary,
    Binary,
    Group
}

/// <summary>
/// Supported unary operators in the AutoMAUI expression language (Issue #11).
/// </summary>
public enum ExpressionUnaryOperator
{
    Not = 0,
    Negate,
    Plus
}

/// <summary>
/// Supported binary operators in the AutoMAUI expression language (Issue #11).
/// </summary>
public enum ExpressionBinaryOperator
{
    // Multiplicative (precedence 6)
    Multiply = 0,
    Divide,
    Modulo,

    // Additive (precedence 5)
    Add,
    Subtract,

    // Relational comparison (precedence 4)
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,

    // Equality (precedence 3)
    Equal,
    NotEqual,

    // Logical AND (precedence 2)
    LogicalAnd,

    // Logical OR (precedence 1)
    LogicalOr
}

/// <summary>
/// Metadata and symbol mapping helpers for <see cref="ExpressionUnaryOperator"/> and <see cref="ExpressionBinaryOperator"/>.
/// </summary>
public static class ExpressionOperators
{
    public static string ToSymbol(this ExpressionUnaryOperator op) => op switch
    {
        ExpressionUnaryOperator.Not => "!",
        ExpressionUnaryOperator.Negate => "-",
        ExpressionUnaryOperator.Plus => "+",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown unary operator.")
    };

    public static bool TryParseUnaryOperator(string? symbol, out ExpressionUnaryOperator op)
    {
        switch (symbol)
        {
            case "!":
                op = ExpressionUnaryOperator.Not;
                return true;
            case "-":
                op = ExpressionUnaryOperator.Negate;
                return true;
            case "+":
                op = ExpressionUnaryOperator.Plus;
                return true;
            default:
                op = default;
                return false;
        }
    }

    public static string ToSymbol(this ExpressionBinaryOperator op) => op switch
    {
        ExpressionBinaryOperator.Multiply => "*",
        ExpressionBinaryOperator.Divide => "/",
        ExpressionBinaryOperator.Modulo => "%",
        ExpressionBinaryOperator.Add => "+",
        ExpressionBinaryOperator.Subtract => "-",
        ExpressionBinaryOperator.LessThan => "<",
        ExpressionBinaryOperator.LessThanOrEqual => "<=",
        ExpressionBinaryOperator.GreaterThan => ">",
        ExpressionBinaryOperator.GreaterThanOrEqual => ">=",
        ExpressionBinaryOperator.Equal => "==",
        ExpressionBinaryOperator.NotEqual => "!=",
        ExpressionBinaryOperator.LogicalAnd => "&&",
        ExpressionBinaryOperator.LogicalOr => "||",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Unknown binary operator.")
    };

    public static bool TryParseBinaryOperator(string? symbol, out ExpressionBinaryOperator op)
    {
        switch (symbol)
        {
            case "*":
                op = ExpressionBinaryOperator.Multiply;
                return true;
            case "/":
                op = ExpressionBinaryOperator.Divide;
                return true;
            case "%":
                op = ExpressionBinaryOperator.Modulo;
                return true;
            case "+":
                op = ExpressionBinaryOperator.Add;
                return true;
            case "-":
                op = ExpressionBinaryOperator.Subtract;
                return true;
            case "<":
                op = ExpressionBinaryOperator.LessThan;
                return true;
            case "<=":
                op = ExpressionBinaryOperator.LessThanOrEqual;
                return true;
            case ">":
                op = ExpressionBinaryOperator.GreaterThan;
                return true;
            case ">=":
                op = ExpressionBinaryOperator.GreaterThanOrEqual;
                return true;
            case "==":
                op = ExpressionBinaryOperator.Equal;
                return true;
            case "!=":
                op = ExpressionBinaryOperator.NotEqual;
                return true;
            case "&&":
                op = ExpressionBinaryOperator.LogicalAnd;
                return true;
            case "||":
                op = ExpressionBinaryOperator.LogicalOr;
                return true;
            default:
                op = default;
                return false;
        }
    }

    public static int GetPrecedence(this ExpressionBinaryOperator op) => op switch
    {
        ExpressionBinaryOperator.LogicalOr => 1,
        ExpressionBinaryOperator.LogicalAnd => 2,
        ExpressionBinaryOperator.Equal or ExpressionBinaryOperator.NotEqual => 3,
        ExpressionBinaryOperator.LessThan or ExpressionBinaryOperator.LessThanOrEqual or
            ExpressionBinaryOperator.GreaterThan or ExpressionBinaryOperator.GreaterThanOrEqual => 4,
        ExpressionBinaryOperator.Add or ExpressionBinaryOperator.Subtract => 5,
        ExpressionBinaryOperator.Multiply or ExpressionBinaryOperator.Divide or ExpressionBinaryOperator.Modulo => 6,
        _ => 0
    };

    public static bool IsArithmetic(this ExpressionBinaryOperator op) =>
        op is ExpressionBinaryOperator.Add
            or ExpressionBinaryOperator.Subtract
            or ExpressionBinaryOperator.Multiply
            or ExpressionBinaryOperator.Divide
            or ExpressionBinaryOperator.Modulo;

    public static bool IsComparison(this ExpressionBinaryOperator op) =>
        op is ExpressionBinaryOperator.LessThan
            or ExpressionBinaryOperator.LessThanOrEqual
            or ExpressionBinaryOperator.GreaterThan
            or ExpressionBinaryOperator.GreaterThanOrEqual;

    public static bool IsEquality(this ExpressionBinaryOperator op) =>
        op is ExpressionBinaryOperator.Equal or ExpressionBinaryOperator.NotEqual;

    public static bool IsLogical(this ExpressionBinaryOperator op) =>
        op is ExpressionBinaryOperator.LogicalAnd or ExpressionBinaryOperator.LogicalOr;
}

