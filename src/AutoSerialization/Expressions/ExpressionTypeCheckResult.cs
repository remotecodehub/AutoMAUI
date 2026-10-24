using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Result of statically validating and type-checking an expression AST or expression string (Issue #11).
/// </summary>
public sealed class ExpressionTypeCheckResult
{
    /// <summary>
    /// The validated <see cref="ExpressionNode"/> AST, or <c>null</c> if parsing failed.
    /// </summary>
    public ExpressionNode? Expression { get; }

    /// <summary>
    /// The inferred <see cref="AutomationTypeDescriptor"/> of the root expression, or <c>null</c> if validation failed.
    /// </summary>
    public AutomationTypeDescriptor? InferredType { get; }

    /// <summary>
    /// Map of inferred types for individual AST nodes visited during type checking.
    /// </summary>
    public IReadOnlyDictionary<ExpressionNode, AutomationTypeDescriptor> NodeTypes { get; }

    /// <summary>
    /// Structured diagnostics emitted during parsing and semantic/type checking.
    /// </summary>
    public IReadOnlyList<PackageDiagnostic> Diagnostics { get; }

    /// <summary>
    /// True when the expression parsed and type-checked with no error-severity diagnostics.
    /// </summary>
    public bool IsValid =>
        Expression is not null &&
        InferredType is not null &&
        InferredType.Kind != AutomationTypeKind.Unknown &&
        Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    public ExpressionTypeCheckResult(
        ExpressionNode? expression,
        AutomationTypeDescriptor? inferredType,
        IReadOnlyDictionary<ExpressionNode, AutomationTypeDescriptor> nodeTypes,
        IReadOnlyList<PackageDiagnostic> diagnostics)
    {
        Expression = expression;
        InferredType = inferredType;
        NodeTypes = nodeTypes ?? throw new ArgumentNullException(nameof(nodeTypes));
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }
}

