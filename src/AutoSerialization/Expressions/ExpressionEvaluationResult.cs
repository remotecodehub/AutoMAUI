using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Categorizes the reason an expression evaluation failed (Issue #11).
/// </summary>
public enum ExpressionEvaluationFailureKind
{
    None = 0,
    SyntaxError,
    TypeError,
    ContextValueNotFound,
    NullReference,
    DivisionByZero,
    EvaluationError
}

/// <summary>
/// Structured, deterministic outcome of evaluating an <see cref="ExpressionNode"/> or expression string (Issue #11).
/// </summary>
public sealed class ExpressionEvaluationResult
{
    public bool IsSuccess { get; }

    public ExpressionValue? TypedValue { get; }

    public object? Value => TypedValue?.Value;

    public AutomationTypeDescriptor? ValueType => TypedValue?.Type;

    public ExpressionEvaluationFailureKind FailureKind { get; }

    public IReadOnlyList<PackageDiagnostic> Diagnostics { get; }

    private ExpressionEvaluationResult(
        bool isSuccess,
        ExpressionValue? typedValue,
        ExpressionEvaluationFailureKind failureKind,
        IReadOnlyList<PackageDiagnostic> diagnostics)
    {
        IsSuccess = isSuccess;
        TypedValue = typedValue;
        FailureKind = failureKind;
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }

    public static ExpressionEvaluationResult Success(ExpressionValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ExpressionEvaluationResult(
            isSuccess: true,
            typedValue: value,
            failureKind: ExpressionEvaluationFailureKind.None,
            diagnostics: Array.Empty<PackageDiagnostic>());
    }

    public static ExpressionEvaluationResult Failure(
        ExpressionEvaluationFailureKind failureKind,
        IReadOnlyList<PackageDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (failureKind == ExpressionEvaluationFailureKind.None)
            throw new ArgumentException("Failure result must specify a non-None failure kind.", nameof(failureKind));

        return new ExpressionEvaluationResult(
            isSuccess: false,
            typedValue: null,
            failureKind: failureKind,
            diagnostics: diagnostics);
    }

    public static ExpressionEvaluationResult Failure(
        ExpressionEvaluationFailureKind failureKind,
        PackageDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return Failure(failureKind, new[] { diagnostic });
    }
}

