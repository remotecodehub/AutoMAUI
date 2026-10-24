using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Stable diagnostic codes for expression lexing, parsing, semantic type-checking,
/// AST serialization, and deterministic evaluation (Issue #11).
/// These constants mirror the corresponding entries in <see cref="DiagnosticCodes"/>
/// so callers within <c>AutoSerialization</c> and consumer assemblies can reference
/// a dedicated expression-scoped type.
/// </summary>
public static class ExpressionDiagnosticCodes
{
    public const string EmptyExpression = DiagnosticCodes.EmptyExpression;
    public const string InvalidExpressionToken = DiagnosticCodes.InvalidExpressionToken;
    public const string UnterminatedStringLiteral = DiagnosticCodes.UnterminatedStringLiteral;
    public const string InvalidExpressionLiteral = DiagnosticCodes.InvalidExpressionLiteral;
    public const string InvalidExpressionIdentifier = DiagnosticCodes.InvalidExpressionIdentifier;
    public const string UnknownExpressionOperator = DiagnosticCodes.UnknownExpressionOperator;
    public const string MissingClosingParenthesis = DiagnosticCodes.MissingClosingParenthesis;
    public const string UnexpectedClosingParenthesis = DiagnosticCodes.UnexpectedClosingParenthesis;
    public const string IncompleteExpression = DiagnosticCodes.IncompleteExpression;
    public const string UnexpectedExpressionToken = DiagnosticCodes.UnexpectedExpressionToken;
    public const string UnresolvedExpressionReference = DiagnosticCodes.UnresolvedExpressionReference;
    public const string UnknownVariableReference = DiagnosticCodes.UnknownVariableReference;
    public const string UnknownNodeReference = DiagnosticCodes.UnknownNodeReference;
    public const string UnknownOutputReference = DiagnosticCodes.UnknownOutputReference;
    public const string UnknownPropertyReference = DiagnosticCodes.UnknownPropertyReference;
    public const string InvalidPropertyAccessTarget = DiagnosticCodes.InvalidPropertyAccessTarget;
    public const string IncompatibleExpressionOperator = DiagnosticCodes.IncompatibleExpressionOperator;
    public const string IncompatibleExpressionOperands = DiagnosticCodes.IncompatibleExpressionOperands;
    public const string IncompatibleExpressionNullability = DiagnosticCodes.IncompatibleExpressionNullability;
    public const string UnsupportedExpressionConversion = DiagnosticCodes.UnsupportedExpressionConversion;
    public const string ExpressionDivisionByZero = DiagnosticCodes.ExpressionDivisionByZero;
    public const string InvalidSemanticExpression = DiagnosticCodes.InvalidSemanticExpression;
    public const string EvaluationContextValueNotFound = DiagnosticCodes.EvaluationContextValueNotFound;
    public const string EvaluationNullReference = DiagnosticCodes.EvaluationNullReference;
    public const string EvaluationFailed = DiagnosticCodes.EvaluationFailed;
    public const string InvalidSerializedExpression = DiagnosticCodes.InvalidSerializedExpression;
}

