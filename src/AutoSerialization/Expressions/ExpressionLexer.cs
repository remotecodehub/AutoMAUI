using System.Globalization;
using System.Text;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Deterministic character-by-character tokenizer for the AutoMAUI expression language (Issue #11).
/// Never invokes reflection, dynamic compilation, or runtime code execution.
/// </summary>
public static class ExpressionLexer
{
    /// <summary>
    /// Maximum allowed character length of a single expression string.
    /// </summary>
    public const int MaxExpressionLength = 8192;

    /// <summary>
    /// Maximum allowed character length of a single identifier token.
    /// </summary>
    public const int MaxIdentifierLength = 128;

    /// <summary>
    /// Tokenizes the specified expression text into a sequence of <see cref="ExpressionToken"/> items
    /// terminated by <see cref="ExpressionTokenKind.EndOfInput"/>, collecting any lexical diagnostics.
    /// </summary>
    public static ExpressionLexResult Tokenize(string? expressionText, string? targetPath = null)
    {
        var tokens = new List<ExpressionToken>();
        var diagnostics = new List<PackageDiagnostic>();

        if (string.IsNullOrWhiteSpace(expressionText))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.EmptyExpression,
                "Expression must not be null, empty, or whitespace.",
                DiagnosticSeverity.Error,
                targetPath));
            tokens.Add(new ExpressionToken(ExpressionTokenKind.EndOfInput, string.Empty, 0, 0));
            return new ExpressionLexResult(tokens, diagnostics);
        }

        if (expressionText.Length > MaxExpressionLength)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionToken,
                $"Expression length ({expressionText.Length}) exceeds the maximum allowed limit of {MaxExpressionLength} characters.",
                DiagnosticSeverity.Error,
                targetPath));
            tokens.Add(new ExpressionToken(ExpressionTokenKind.EndOfInput, string.Empty, expressionText.Length, 0));
            return new ExpressionLexResult(tokens, diagnostics);
        }

        int pos = 0;
        int len = expressionText.Length;

        while (pos < len)
        {
            char c = expressionText[pos];

            if (char.IsWhiteSpace(c))
            {
                pos++;
                continue;
            }

            if (c == '"')
            {
                ScanStringLiteral(expressionText, ref pos, tokens, diagnostics, targetPath);
                continue;
            }

            if (c == '\'')
            {
                ScanSingleQuotedInvalidLiteral(expressionText, ref pos, diagnostics, targetPath);
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                ScanNumberLiteral(expressionText, ref pos, tokens, diagnostics, targetPath);
                continue;
            }

            if (IsIdentifierStart(c))
            {
                ScanIdentifierOrKeyword(expressionText, ref pos, tokens, diagnostics, targetPath);
                continue;
            }

            switch (c)
            {
                case '.':
                    bool isMemberAccessDot =
                        tokens.Count > 0 &&
                        tokens[^1].Kind is ExpressionTokenKind.Identifier or ExpressionTokenKind.CloseParen;

                    if (!isMemberAccessDot && pos + 1 < len && char.IsAsciiDigit(expressionText[pos + 1]))
                    {
                        int start = pos;
                        pos++;
                        while (pos < len && (char.IsAsciiLetterOrDigit(expressionText[pos]) || expressionText[pos] == '.'))
                        {
                            pos++;
                        }
                        string invalidLeadingDot = expressionText[start..pos];
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                            $"Numeric literal '{invalidLeadingDot}' at position {start} must have a leading digit before the decimal point.",
                            DiagnosticSeverity.Error,
                            targetPath));
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Dot, ".", pos, 1));
                        pos++;
                    }
                    break;

                case '(':
                    tokens.Add(new ExpressionToken(ExpressionTokenKind.OpenParen, "(", pos, 1));
                    pos++;
                    break;

                case ')':
                    tokens.Add(new ExpressionToken(ExpressionTokenKind.CloseParen, ")", pos, 1));
                    pos++;
                    break;

                case '$':
                    tokens.Add(new ExpressionToken(ExpressionTokenKind.Dollar, "$", pos, 1));
                    pos++;
                    break;

                case '@':
                    tokens.Add(new ExpressionToken(ExpressionTokenKind.At, "@", pos, 1));
                    pos++;
                    break;

                case '+':
                    if (pos + 1 < len && (expressionText[pos + 1] == '+' || expressionText[pos + 1] == '='))
                    {
                        string op = expressionText.Substring(pos, 2);
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '{op}' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Plus, "+", pos, 1));
                        pos++;
                    }
                    break;

                case '-':
                    if (pos + 1 < len && (expressionText[pos + 1] == '-' || expressionText[pos + 1] == '=' || expressionText[pos + 1] == '>'))
                    {
                        string op = expressionText.Substring(pos, 2);
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '{op}' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Minus, "-", pos, 1));
                        pos++;
                    }
                    break;

                case '*':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '*=' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Star, "*", pos, 1));
                        pos++;
                    }
                    break;

                case '/':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '/=' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Slash, "/", pos, 1));
                        pos++;
                    }
                    break;

                case '%':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '%=' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Percent, "%", pos, 1));
                        pos++;
                    }
                    break;

                case '=':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.EqualEqual, "==", pos, 2));
                        pos += 2;
                    }
                    else if (pos + 1 < len && expressionText[pos + 1] == '>')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '=>' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported assignment operator '=' at position {pos}. Use '==' for equality comparison.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                    }
                    break;

                case '!':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.BangEqual, "!=", pos, 2));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Bang, "!", pos, 1));
                        pos++;
                    }
                    break;

                case '<':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.LessEqual, "<=", pos, 2));
                        pos += 2;
                    }
                    else if (pos + 1 < len && expressionText[pos + 1] == '<')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported bitwise shift operator '<<' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Less, "<", pos, 1));
                        pos++;
                    }
                    break;

                case '>':
                    if (pos + 1 < len && expressionText[pos + 1] == '=')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.GreaterEqual, ">=", pos, 2));
                        pos += 2;
                    }
                    else if (pos + 1 < len && expressionText[pos + 1] == '>')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported bitwise shift operator '>>' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.Greater, ">", pos, 1));
                        pos++;
                    }
                    break;

                case '&':
                    if (pos + 1 < len && expressionText[pos + 1] == '&')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.AmpersandAmpersand, "&&", pos, 2));
                        pos += 2;
                    }
                    else
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported bitwise operator '&' at position {pos}. Use '&&' for logical AND.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                    }
                    break;

                case '|':
                    if (pos + 1 < len && expressionText[pos + 1] == '|')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.PipePipe, "||", pos, 2));
                        pos += 2;
                    }
                    else
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported bitwise operator '|' at position {pos}. Use '||' for logical OR.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                    }
                    break;

                case ':':
                    if (pos + 1 < len && expressionText[pos + 1] == ':')
                    {
                        tokens.Add(new ExpressionToken(ExpressionTokenKind.DoubleColon, "::", pos, 2));
                        pos += 2;
                    }
                    else
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator ':' at position {pos}. Use '::' for explicit node output reference.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                    }
                    break;

                case '?':
                case '^':
                case '~':
                    if (c == '?' && pos + 1 < len && expressionText[pos + 1] == '?')
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '??' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos += 2;
                    }
                    else
                    {
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.UnknownExpressionOperator,
                            $"Unsupported operator '{c}' at position {pos}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                    }
                    break;

                default:
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidExpressionToken,
                        $"Unexpected character '{c}' at position {pos}.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    pos++;
                    break;
            }
        }

        tokens.Add(new ExpressionToken(ExpressionTokenKind.EndOfInput, string.Empty, len, 0));
        return new ExpressionLexResult(tokens, diagnostics);
    }

    public static bool IsValidIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxIdentifierLength)
            return false;

        if (!IsIdentifierStart(value[0]))
            return false;

        for (int i = 1; i < value.Length; i++)
        {
            if (!IsIdentifierPart(value[i]))
                return false;
        }

        return true;
    }

    private static bool IsIdentifierStart(char c) =>
        char.IsAsciiLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c) =>
        char.IsAsciiLetterOrDigit(c) || c == '_';

    private static void ScanStringLiteral(
        string text,
        ref int pos,
        List<ExpressionToken> tokens,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        int start = pos;
        pos++; // skip opening '"'
        var sb = new StringBuilder();
        bool terminated = false;
        bool hasInvalidEscape = false;

        while (pos < text.Length)
        {
            char c = text[pos];
            if (c == '"')
            {
                pos++;
                terminated = true;
                break;
            }

            if (c == '\r' || c == '\n')
            {
                break;
            }

            if (c == '\\')
            {
                pos++;
                if (pos >= text.Length)
                {
                    break;
                }

                char esc = text[pos];
                switch (esc)
                {
                    case '"':
                        sb.Append('"');
                        pos++;
                        break;
                    case '\\':
                        sb.Append('\\');
                        pos++;
                        break;
                    case 'n':
                        sb.Append('\n');
                        pos++;
                        break;
                    case 'r':
                        sb.Append('\r');
                        pos++;
                        break;
                    case 't':
                        sb.Append('\t');
                        pos++;
                        break;
                    case '0':
                        sb.Append('\0');
                        pos++;
                        break;
                    default:
                        hasInvalidEscape = true;
                        diagnostics.Add(new PackageDiagnostic(
                            ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                            $"Invalid escape sequence '\\{esc}' in string literal at position {pos - 1}.",
                            DiagnosticSeverity.Error,
                            targetPath));
                        pos++;
                        break;
                }

                continue;
            }

            sb.Append(c);
            pos++;
        }

        if (!terminated)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.UnterminatedStringLiteral,
                $"Unterminated string literal starting at position {start}.",
                DiagnosticSeverity.Error,
                targetPath));
            return;
        }

        if (!hasInvalidEscape)
        {
            string raw = text[start..pos];
            tokens.Add(new ExpressionToken(
                ExpressionTokenKind.StringLiteral,
                raw,
                start,
                pos - start,
                sb.ToString()));
        }
    }

    private static void ScanSingleQuotedInvalidLiteral(
        string text,
        ref int pos,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        int start = pos;
        pos++;
        while (pos < text.Length && text[pos] != '\'' && text[pos] != '\r' && text[pos] != '\n')
        {
            if (text[pos] == '\\' && pos + 1 < text.Length)
                pos += 2;
            else
                pos++;
        }

        if (pos < text.Length && text[pos] == '\'')
            pos++;

        string raw = text[start..pos];
        diagnostics.Add(new PackageDiagnostic(
            ExpressionDiagnosticCodes.InvalidExpressionLiteral,
            $"Single-quoted literal '{raw}' at position {start} is not supported. Use double quotes for string literals.",
            DiagnosticSeverity.Error,
            targetPath));
    }

    private static void ScanNumberLiteral(
        string text,
        ref int pos,
        List<ExpressionToken> tokens,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        int start = pos;
        int len = text.Length;
        bool isFloatingPoint = false;

        while (pos < len && char.IsAsciiDigit(text[pos]))
        {
            pos++;
        }

        // Check for decimal point
        if (pos < len && text[pos] == '.')
        {
            if (pos + 1 < len && char.IsAsciiDigit(text[pos + 1]))
            {
                isFloatingPoint = true;
                pos++; // consume '.'
                while (pos < len && char.IsAsciiDigit(text[pos]))
                {
                    pos++;
                }

                // Check for a second decimal point immediately followed by digits (e.g. 1.2.3)
                if (pos < len && text[pos] == '.' && pos + 1 < len && char.IsAsciiDigit(text[pos + 1]))
                {
                    while (pos < len && (char.IsAsciiDigit(text[pos]) || text[pos] == '.'))
                    {
                        pos++;
                    }
                    string malformed = text[start..pos];
                    diagnostics.Add(new PackageDiagnostic(
                        ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                        $"Malformed numeric literal '{malformed}' at position {start}.",
                        DiagnosticSeverity.Error,
                        targetPath));
                    return;
                }
            }
            else if (pos + 1 >= len || !IsIdentifierStart(text[pos + 1]))
            {
                // Trailing decimal point like "10." not followed by a property identifier
                pos++;
                string malformed = text[start..pos];
                diagnostics.Add(new PackageDiagnostic(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Numeric literal '{malformed}' at position {start} has a trailing decimal point without fractional digits.",
                    DiagnosticSeverity.Error,
                    targetPath));
                return;
            }
        }

        // Check for scientific notation exponent
        if (pos < len && (text[pos] == 'e' || text[pos] == 'E'))
        {
            isFloatingPoint = true;
            pos++; // consume 'e'/'E'
            if (pos < len && (text[pos] == '+' || text[pos] == '-'))
            {
                pos++;
            }

            int expStart = pos;
            while (pos < len && char.IsAsciiDigit(text[pos]))
            {
                pos++;
            }

            if (pos == expStart)
            {
                while (pos < len && IsIdentifierPart(text[pos]))
                {
                    pos++;
                }
                string malformed = text[start..pos];
                diagnostics.Add(new PackageDiagnostic(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Malformed exponent in numeric literal '{malformed}' at position {start}.",
                    DiagnosticSeverity.Error,
                    targetPath));
                return;
            }
        }

        // Check for explicit long suffix 'L' or 'l' on integer literals
        bool hasLongSuffix = false;
        if (!isFloatingPoint && pos < len && (text[pos] == 'L' || text[pos] == 'l'))
        {
            hasLongSuffix = true;
            pos++;
        }

        // Any trailing identifier characters (e.g. 42abc, 3.14f, 0x10) make the literal invalid
        if (pos < len && IsIdentifierPart(text[pos]))
        {
            while (pos < len && IsIdentifierPart(text[pos]))
            {
                pos++;
            }
            string malformed = text[start..pos];
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                $"Invalid numeric literal '{malformed}' at position {start}.",
                DiagnosticSeverity.Error,
                targetPath));
            return;
        }

        string rawText = text[start..pos];

        if (isFloatingPoint)
        {
            if (double.TryParse(rawText, NumberStyles.Float, CultureInfo.InvariantCulture, out double dblVal) &&
                !double.IsInfinity(dblVal) &&
                !double.IsNaN(dblVal))
            {
                tokens.Add(new ExpressionToken(
                    ExpressionTokenKind.DoubleLiteral,
                    rawText,
                    start,
                    pos - start,
                    dblVal));
            }
            else
            {
                diagnostics.Add(new PackageDiagnostic(
                    ExpressionDiagnosticCodes.InvalidExpressionLiteral,
                    $"Floating-point literal '{rawText}' at position {start} is out of range or invalid.",
                    DiagnosticSeverity.Error,
                    targetPath));
            }

            return;
        }

        string digitsOnly = hasLongSuffix ? rawText[..^1] : rawText;

        if (!hasLongSuffix && int.TryParse(digitsOnly, NumberStyles.None, CultureInfo.InvariantCulture, out int intVal))
        {
            tokens.Add(new ExpressionToken(
                ExpressionTokenKind.IntegerLiteral,
                rawText,
                start,
                pos - start,
                intVal));
            return;
        }

        if (long.TryParse(digitsOnly, NumberStyles.None, CultureInfo.InvariantCulture, out long longVal))
        {
            tokens.Add(new ExpressionToken(
                ExpressionTokenKind.LongLiteral,
                rawText,
                start,
                pos - start,
                longVal));
            return;
        }

        diagnostics.Add(new PackageDiagnostic(
            ExpressionDiagnosticCodes.InvalidExpressionLiteral,
            $"Integer literal '{rawText}' at position {start} exceeds the 64-bit signed integer range.",
            DiagnosticSeverity.Error,
            targetPath));
    }

    private static void ScanIdentifierOrKeyword(
        string text,
        ref int pos,
        List<ExpressionToken> tokens,
        List<PackageDiagnostic> diagnostics,
        string? targetPath)
    {
        int start = pos;
        int len = text.Length;

        while (pos < len && IsIdentifierPart(text[pos]))
        {
            pos++;
        }

        // Check for CLR generic backtick (e.g. List`1) immediately attached to an identifier
        if (pos < len && text[pos] == '`')
        {
            pos++;
            while (pos < len && IsIdentifierPart(text[pos]))
            {
                pos++;
            }
            string invalidClrIdent = text[start..pos];
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Identifier '{invalidClrIdent}' at position {start} contains forbidden CLR generic syntax.",
                DiagnosticSeverity.Error,
                targetPath));
            return;
        }

        string ident = text[start..pos];
        if (ident.Length > MaxIdentifierLength)
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                $"Identifier at position {start} exceeds the maximum allowed length of {MaxIdentifierLength} characters.",
                DiagnosticSeverity.Error,
                targetPath));
            return;
        }

        if (string.Equals(ident, "true", StringComparison.Ordinal))
        {
            tokens.Add(new ExpressionToken(ExpressionTokenKind.BooleanLiteral, ident, start, ident.Length, true));
            return;
        }

        if (string.Equals(ident, "false", StringComparison.Ordinal))
        {
            tokens.Add(new ExpressionToken(ExpressionTokenKind.BooleanLiteral, ident, start, ident.Length, false));
            return;
        }

        if (string.Equals(ident, "null", StringComparison.Ordinal))
        {
            tokens.Add(new ExpressionToken(ExpressionTokenKind.NullLiteral, ident, start, ident.Length, null));
            return;
        }

        tokens.Add(new ExpressionToken(ExpressionTokenKind.Identifier, ident, start, ident.Length, ident));
    }
}
