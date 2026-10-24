using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Represents a single lexical token within an automation expression.
/// </summary>
public sealed record ExpressionToken(
    ExpressionTokenKind Kind,
    string Text,
    int Position,
    int Length,
    object? LiteralValue = null);

/// <summary>
/// Result of tokenizing an expression string with <see cref="ExpressionLexer"/>.
/// </summary>
public sealed class ExpressionLexResult
{
    public IReadOnlyList<ExpressionToken> Tokens { get; }
    public IReadOnlyList<PackageDiagnostic> Diagnostics { get; }
    public bool IsValid => Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    public ExpressionLexResult(
        IReadOnlyList<ExpressionToken> tokens,
        IReadOnlyList<PackageDiagnostic> diagnostics)
    {
        Tokens = tokens ?? throw new ArgumentNullException(nameof(tokens));
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }
}
