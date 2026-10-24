namespace AutoSerialization;

/// <summary>
/// Configuration options controlling static semantic and type validation of an <see cref="ExpressionNode"/> (Issue #11).
/// </summary>
public sealed class ExpressionValidationOptions
{
    /// <summary>
    /// Optional type registry containing declared variables, service descriptors, and structured type schemas.
    /// </summary>
    public AutomationTypeRegistry? TypeRegistry { get; init; }

    /// <summary>
    /// Optional graph document providing node declarations, port types, and variable nodes.
    /// </summary>
    public AutomationGraphDocument? GraphDocument { get; init; }

    /// <summary>
    /// Optional expected result type for the overall expression (e.g. <see cref="AutomationTypeDescriptor.Boolean"/>
    /// for conditional branch expressions).
    /// </summary>
    public AutomationTypeDescriptor? ExpectedResultType { get; init; }

    /// <summary>
    /// When <c>true</c>, variable references must be declared in <see cref="TypeRegistry"/> or <see cref="GraphDocument"/>.
    /// When <c>null</c> (default), defaults to <c>true</c> if <see cref="TypeRegistry"/> is provided, and <c>false</c> otherwise.
    /// </summary>
    public bool? RequireDeclaredVariables { get; init; }

    /// <summary>
    /// When <c>true</c>, node output references must resolve against <see cref="GraphDocument"/>.
    /// When <c>null</c> (default), defaults to <c>true</c> if <see cref="GraphDocument"/> or <see cref="TypeRegistry"/> is provided.
    /// </summary>
    public bool? RequireKnownNodes { get; init; }

    /// <summary>
    /// When <c>true</c>, allows nullable operands in arithmetic, comparison, logical, and property access expressions.
    /// Defaults to <c>false</c> (strict nullability safety).
    /// </summary>
    public bool AllowNullableOperands { get; init; }

    /// <summary>
    /// Optional diagnostic target path (e.g. <c>nodes[check_total].controlFlow.condition</c>).
    /// </summary>
    public string? TargetPath { get; init; }

    public static ExpressionValidationOptions Default { get; } = new();
}

