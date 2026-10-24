using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Result of parsing an expression string or token stream into an <see cref="ExpressionNode"/> AST.
/// </summary>
public sealed class ExpressionParseResult
{
    public ExpressionNode? Expression { get; }
    public IReadOnlyList<PackageDiagnostic> Diagnostics { get; }
    public bool IsValid => Expression is not null && Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);

    public ExpressionParseResult(
        ExpressionNode? expression,
        IReadOnlyList<PackageDiagnostic> diagnostics)
    {
        Expression = expression;
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }
}

/// <summary>
/// Deterministic recursive-descent parser for the AutoMAUI expression language (Issue #11).
/// Produces a pure, serializable <see cref="ExpressionNode"/> AST without evaluating values or
/// invoking C#/Roslyn/reflection.
/// </summary>
public static class ExpressionParser
{
    /// <summary>
    /// Maximum allowed expression nesting depth (parentheses and unary operators).
    /// </summary>
    public const int MaxNestingDepth = 64;

    private static readonly HashSet<string> ForbiddenCSharpKeywords = new(StringComparer.Ordinal)
    {
        "new",
        "typeof",
        "nameof",
        "sizeof",
        "default",
        "delegate",
        "async",
        "await",
        "throw",
        "checked",
        "unchecked",
        "stackalloc"
    };

    /// <summary>
    /// Parses the specified expression text into an <see cref="ExpressionParseResult"/>.
    /// </summary>
    public static ExpressionParseResult Parse(string? expressionText, string? targetPath = null)
    {
        var lexResult = ExpressionLexer.Tokenize(expressionText, targetPath);
        if (!lexResult.IsValid)
        {
            return new ExpressionParseResult(null, lexResult.Diagnostics);
        }

        return Parse(lexResult.Tokens, targetPath);
    }

    /// <summary>
    /// Attempts to parse the specified expression text into an <see cref="ExpressionNode"/>.
    /// </summary>
    public static bool TryParse(
        string? expressionText,
        out ExpressionNode? expression,
        out IReadOnlyList<PackageDiagnostic> diagnostics,
        string? targetPath = null)
    {
        var result = Parse(expressionText, targetPath);
        expression = result.Expression;
        diagnostics = result.Diagnostics;
        return result.IsValid;
    }

    /// <summary>
    /// Parses a pre-tokenized <see cref="ExpressionToken"/> sequence into an <see cref="ExpressionParseResult"/>.
    /// </summary>
    public static ExpressionParseResult Parse(IReadOnlyList<ExpressionToken> tokens, string? targetPath = null)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        var diagnostics = new List<PackageDiagnostic>();
        if (tokens.Count == 0 || (tokens.Count == 1 && tokens[0].Kind == ExpressionTokenKind.EndOfInput))
        {
            diagnostics.Add(new PackageDiagnostic(
                ExpressionDiagnosticCodes.EmptyExpression,
                "Expression must not be empty.",
                DiagnosticSeverity.Error,
                targetPath));
            return new ExpressionParseResult(null, diagnostics);
        }

        var context = new ParserContext(tokens, diagnostics, targetPath);
        var expr = context.ParseExpression(depth: 0);

        if (expr is not null && context.Diagnostics.Count == 0 && !context.IsAtEnd)
        {
            var leftover = context.Current;
            if (leftover.Kind == ExpressionTokenKind.CloseParen)
            {
                context.AddError(
                    ExpressionDiagnosticCodes.UnexpectedClosingParenthesis,
                    $"Unexpected closing parenthesis ')' at position {leftover.Position}.");
            }
            else if (leftover.Kind == ExpressionTokenKind.OpenParen)
            {
                context.AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"Function or method invocation '(' at position {leftover.Position} is not allowed in automation expressions.");
            }
            else
            {
                context.AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"Unexpected token '{leftover.Text}' at position {leftover.Position}.");
            }
        }

        return new ExpressionParseResult(
            context.Diagnostics.Count == 0 ? expr : null,
            context.Diagnostics);
    }

    private sealed class ParserContext
    {
        private readonly IReadOnlyList<ExpressionToken> _tokens;
        private readonly string? _targetPath;
        private int _index;

        public List<PackageDiagnostic> Diagnostics { get; }

        public ParserContext(
            IReadOnlyList<ExpressionToken> tokens,
            List<PackageDiagnostic> diagnostics,
            string? targetPath)
        {
            _tokens = tokens;
            Diagnostics = diagnostics;
            _targetPath = targetPath;
        }

        public ExpressionToken Current =>
            _index < _tokens.Count ? _tokens[_index] : _tokens[^1];

        public ExpressionToken Peek(int offset = 1) =>
            _index + offset < _tokens.Count ? _tokens[_index + offset] : _tokens[^1];

        public bool IsAtEnd => Current.Kind == ExpressionTokenKind.EndOfInput;

        public ExpressionToken Advance()
        {
            var current = Current;
            if (_index < _tokens.Count - 1)
                _index++;
            return current;
        }

        public void AddError(string code, string message)
        {
            Diagnostics.Add(new PackageDiagnostic(code, message, DiagnosticSeverity.Error, _targetPath));
        }

        public ExpressionNode? ParseExpression(int depth)
        {
            if (depth > MaxNestingDepth)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidSemanticExpression,
                    $"Expression nesting depth exceeds maximum allowed depth of {MaxNestingDepth}.");
                return null;
            }

            return ParseLogicalOr(depth);
        }

        // Level 8 (lowest): Logical OR (||), left-associative
        private ExpressionNode? ParseLogicalOr(int depth)
        {
            var left = ParseLogicalAnd(depth);
            if (left is null)
                return null;

            while (Current.Kind == ExpressionTokenKind.PipePipe)
            {
                var opToken = Advance();
                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseLogicalAnd(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(ExpressionBinaryOperator.LogicalOr, left, right);
            }

            return left;
        }

        // Level 7: Logical AND (&&), left-associative
        private ExpressionNode? ParseLogicalAnd(int depth)
        {
            var left = ParseEquality(depth);
            if (left is null)
                return null;

            while (Current.Kind == ExpressionTokenKind.AmpersandAmpersand)
            {
                var opToken = Advance();
                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseEquality(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(ExpressionBinaryOperator.LogicalAnd, left, right);
            }

            return left;
        }

        // Level 6: Equality (==, !=), left-associative
        private ExpressionNode? ParseEquality(int depth)
        {
            var left = ParseComparison(depth);
            if (left is null)
                return null;

            while (Current.Kind is ExpressionTokenKind.EqualEqual or ExpressionTokenKind.BangEqual)
            {
                var opToken = Advance();
                var binaryOp = opToken.Kind == ExpressionTokenKind.EqualEqual
                    ? ExpressionBinaryOperator.Equal
                    : ExpressionBinaryOperator.NotEqual;

                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseComparison(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(binaryOp, left, right);
            }

            return left;
        }

        // Level 5: Comparison (<, <=, >, >=), left-associative
        private ExpressionNode? ParseComparison(int depth)
        {
            var left = ParseAdditive(depth);
            if (left is null)
                return null;

            while (Current.Kind is ExpressionTokenKind.Less
                or ExpressionTokenKind.LessEqual
                or ExpressionTokenKind.Greater
                or ExpressionTokenKind.GreaterEqual)
            {
                var opToken = Advance();
                var binaryOp = opToken.Kind switch
                {
                    ExpressionTokenKind.Less => ExpressionBinaryOperator.LessThan,
                    ExpressionTokenKind.LessEqual => ExpressionBinaryOperator.LessThanOrEqual,
                    ExpressionTokenKind.Greater => ExpressionBinaryOperator.GreaterThan,
                    _ => ExpressionBinaryOperator.GreaterThanOrEqual
                };

                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseAdditive(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(binaryOp, left, right);
            }

            return left;
        }

        // Level 4: Additive (+, -), left-associative
        private ExpressionNode? ParseAdditive(int depth)
        {
            var left = ParseMultiplicative(depth);
            if (left is null)
                return null;

            while (Current.Kind is ExpressionTokenKind.Plus or ExpressionTokenKind.Minus)
            {
                var opToken = Advance();
                var binaryOp = opToken.Kind == ExpressionTokenKind.Plus
                    ? ExpressionBinaryOperator.Add
                    : ExpressionBinaryOperator.Subtract;

                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseMultiplicative(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(binaryOp, left, right);
            }

            return left;
        }

        // Level 3: Multiplicative (*, /, %), left-associative
        private ExpressionNode? ParseMultiplicative(int depth)
        {
            var left = ParseUnary(depth);
            if (left is null)
                return null;

            while (Current.Kind is ExpressionTokenKind.Star or ExpressionTokenKind.Slash or ExpressionTokenKind.Percent)
            {
                var opToken = Advance();
                var binaryOp = opToken.Kind switch
                {
                    ExpressionTokenKind.Star => ExpressionBinaryOperator.Multiply,
                    ExpressionTokenKind.Slash => ExpressionBinaryOperator.Divide,
                    _ => ExpressionBinaryOperator.Modulo
                };

                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var right = ParseUnary(depth);
                if (right is null)
                    return null;

                left = new BinaryExpression(binaryOp, left, right);
            }

            return left;
        }

        // Level 2: Unary (!, -, +), right-associative
        private ExpressionNode? ParseUnary(int depth)
        {
            if (depth > MaxNestingDepth)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidSemanticExpression,
                    $"Expression nesting depth exceeds maximum allowed depth of {MaxNestingDepth}.");
                return null;
            }

            if (Current.Kind is ExpressionTokenKind.Bang or ExpressionTokenKind.Minus or ExpressionTokenKind.Plus)
            {
                var opToken = Advance();
                var unaryOp = opToken.Kind switch
                {
                    ExpressionTokenKind.Bang => ExpressionUnaryOperator.Not,
                    ExpressionTokenKind.Minus => ExpressionUnaryOperator.Negate,
                    _ => ExpressionUnaryOperator.Plus
                };

                if (IsMissingRightOperand())
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected an operand after unary operator '{opToken.Text}' at position {opToken.Position}.");
                    return null;
                }

                var operand = ParseUnary(depth + 1);
                if (operand is null)
                    return null;

                return new UnaryExpression(unaryOp, operand);
            }

            return ParsePostfix(depth);
        }

        // Level 1: Primary and postfix property access (.PropertyName)
        private ExpressionNode? ParsePostfix(int depth)
        {
            var expr = ParsePrimary(depth);
            if (expr is null)
                return null;

            while (Current.Kind == ExpressionTokenKind.Dot)
            {
                var dotToken = Advance();
                if (IsAtEnd)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete expression: expected a property identifier after '.' at position {dotToken.Position}.");
                    return null;
                }

                if (Current.Kind != ExpressionTokenKind.Identifier &&
                    Current.Kind != ExpressionTokenKind.BooleanLiteral &&
                    Current.Kind != ExpressionTokenKind.NullLiteral)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Expected a valid property identifier after '.' at position {Current.Position}, but found '{Current.Text}'.");
                    return null;
                }

                if (Current.Kind is ExpressionTokenKind.BooleanLiteral or ExpressionTokenKind.NullLiteral)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Reserved literal keyword '{Current.Text}' at position {Current.Position} cannot be used as a property identifier.");
                    return null;
                }

                var propToken = Advance();
                if (Current.Kind == ExpressionTokenKind.OpenParen)
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                        $"Method invocation '{propToken.Text}(...)' at position {propToken.Position} is not allowed in automation expressions.");
                    return null;
                }

                expr = new PropertyAccessExpression(expr, propToken.Text);
            }

            return expr;
        }

        private ExpressionNode? ParsePrimary(int depth)
        {
            var token = Current;

            switch (token.Kind)
            {
                case ExpressionTokenKind.StringLiteral:
                    Advance();
                    return LiteralExpression.String((string)token.LiteralValue!);

                case ExpressionTokenKind.IntegerLiteral:
                    Advance();
                    return LiteralExpression.Int((int)token.LiteralValue!);

                case ExpressionTokenKind.LongLiteral:
                    Advance();
                    return LiteralExpression.Long((long)token.LiteralValue!);

                case ExpressionTokenKind.DoubleLiteral:
                    Advance();
                    return LiteralExpression.Double((double)token.LiteralValue!);

                case ExpressionTokenKind.BooleanLiteral:
                    Advance();
                    return LiteralExpression.Bool((bool)token.LiteralValue!);

                case ExpressionTokenKind.NullLiteral:
                    Advance();
                    return LiteralExpression.Null();

                case ExpressionTokenKind.OpenParen:
                    return ParseGroupedExpression(depth);

                case ExpressionTokenKind.CloseParen:
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedClosingParenthesis,
                        $"Unexpected closing parenthesis ')' at position {token.Position}.");
                    return null;

                case ExpressionTokenKind.Dollar:
                    return ParseDollarVariableReference();

                case ExpressionTokenKind.At:
                    return ParseAtNodeOutputReference();

                case ExpressionTokenKind.Identifier:
                    return ParseIdentifierPrimary();

                case ExpressionTokenKind.EndOfInput:
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        "Unexpected end of expression.");
                    return null;

                default:
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                        $"Unexpected token '{token.Text}' at position {token.Position}.");
                    return null;
            }
        }

        private ExpressionNode? ParseGroupedExpression(int depth)
        {
            var openToken = Advance(); // consume '('
            if (Current.Kind == ExpressionTokenKind.CloseParen)
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompleteExpression,
                    $"Empty parentheses '()' at position {openToken.Position} are not a valid expression.");
                return null;
            }

            var inner = ParseExpression(depth + 1);
            if (inner is null)
                return null;

            if (Current.Kind != ExpressionTokenKind.CloseParen)
            {
                AddError(
                    ExpressionDiagnosticCodes.MissingClosingParenthesis,
                    $"Missing closing parenthesis ')' for '(' opened at position {openToken.Position}.");
                return null;
            }

            Advance(); // consume ')'
            return new GroupExpression(inner);
        }

        private ExpressionNode? ParseDollarVariableReference()
        {
            var dollarToken = Advance(); // consume '$'
            if (Current.Kind != ExpressionTokenKind.Identifier)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Expected a valid variable identifier after '$' at position {dollarToken.Position}.");
                return null;
            }

            var ident = Advance();
            if (Current.Kind == ExpressionTokenKind.OpenParen)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"Function invocation '${ident.Text}(...)' at position {ident.Position} is not allowed in automation expressions.");
                return null;
            }

            return new VariableReferenceExpression(ident.Text);
        }

        private ExpressionNode? ParseAtNodeOutputReference()
        {
            var atToken = Advance(); // consume '@'
            if (Current.Kind != ExpressionTokenKind.Identifier)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Expected a valid node identifier after '@' at position {atToken.Position}.");
                return null;
            }

            var nodeIdent = Advance();
            if (Current.Kind is not (ExpressionTokenKind.Dot or ExpressionTokenKind.DoubleColon))
            {
                AddError(
                    ExpressionDiagnosticCodes.IncompleteExpression,
                    $"Node output reference '@{nodeIdent.Text}' at position {atToken.Position} must specify an output port (e.g., '@{nodeIdent.Text}.output').");
                return null;
            }

            var sepToken = Advance(); // consume '.' or '::'
            if (Current.Kind != ExpressionTokenKind.Identifier)
            {
                AddError(
                    ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                    $"Expected a valid output port identifier after '{sepToken.Text}' in node reference '@{nodeIdent.Text}' at position {sepToken.Position}.");
                return null;
            }

            var outputIdent = Advance();
            if (Current.Kind == ExpressionTokenKind.OpenParen)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"Method invocation '@{nodeIdent.Text}.{outputIdent.Text}(...)' at position {outputIdent.Position} is not allowed in automation expressions.");
                return null;
            }

            return new NodeOutputReferenceExpression(nodeIdent.Text, outputIdent.Text);
        }

        private ExpressionNode? ParseIdentifierPrimary()
        {
            var identToken = Advance();

            // Reject forbidden C# keywords when used as constructs (e.g. new Foo(), typeof(int), throw ...)
            if (ForbiddenCSharpKeywords.Contains(identToken.Text) &&
                Current.Kind is ExpressionTokenKind.OpenParen or ExpressionTokenKind.Identifier)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"C# construct '{identToken.Text}' at position {identToken.Position} is not allowed in automation expressions.");
                return null;
            }

            // Reject function calls like foo(...)
            if (Current.Kind == ExpressionTokenKind.OpenParen)
            {
                AddError(
                    ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                    $"Function or method invocation '{identToken.Text}(...)' at position {identToken.Position} is not allowed in automation expressions.");
                return null;
            }

            // Explicit nodeId::outputName syntax
            if (Current.Kind == ExpressionTokenKind.DoubleColon)
            {
                var colonToken = Advance(); // consume '::'
                if (Current.Kind != ExpressionTokenKind.Identifier)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Expected a valid output identifier after '::' at position {colonToken.Position}.");
                    return null;
                }

                var outputToken = Advance();
                if (Current.Kind == ExpressionTokenKind.OpenParen)
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                        $"Method invocation '{identToken.Text}::{outputToken.Text}(...)' at position {outputToken.Position} is not allowed in automation expressions.");
                    return null;
                }

                return new NodeOutputReferenceExpression(identToken.Text, outputToken.Text);
            }

            // Explicit var.<name> / variable.<name> / variables.<name> syntax
            if ((string.Equals(identToken.Text, "var", StringComparison.Ordinal) ||
                 string.Equals(identToken.Text, "variable", StringComparison.Ordinal) ||
                 string.Equals(identToken.Text, "variables", StringComparison.Ordinal)) &&
                Current.Kind == ExpressionTokenKind.Dot)
            {
                var dotToken = Advance(); // consume '.'
                if (IsAtEnd)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete variable reference: expected variable identifier after '{identToken.Text}.' at position {dotToken.Position}.");
                    return null;
                }

                if (Current.Kind != ExpressionTokenKind.Identifier)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Expected a valid variable identifier after '{identToken.Text}.' at position {Current.Position}.");
                    return null;
                }

                var varNameToken = Advance();
                if (Current.Kind == ExpressionTokenKind.OpenParen)
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                        $"Function invocation '{identToken.Text}.{varNameToken.Text}(...)' at position {varNameToken.Position} is not allowed in automation expressions.");
                    return null;
                }

                return new VariableReferenceExpression(varNameToken.Text);
            }

            // Explicit node.<nodeId>.<outputName> / nodes.<nodeId>.<outputName> syntax
            if ((string.Equals(identToken.Text, "node", StringComparison.Ordinal) ||
                 string.Equals(identToken.Text, "nodes", StringComparison.Ordinal)) &&
                Current.Kind == ExpressionTokenKind.Dot)
            {
                var dotToken = Advance(); // consume '.'
                if (IsAtEnd)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete node reference: expected node identifier after '{identToken.Text}.' at position {dotToken.Position}.");
                    return null;
                }

                if (Current.Kind != ExpressionTokenKind.Identifier)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Expected a valid node identifier after '{identToken.Text}.' at position {Current.Position}.");
                    return null;
                }

                var nodeIdToken = Advance();
                if (Current.Kind is not (ExpressionTokenKind.Dot or ExpressionTokenKind.DoubleColon))
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Node output reference '{identToken.Text}.{nodeIdToken.Text}' at position {identToken.Position} must specify an output port (e.g., '{identToken.Text}.{nodeIdToken.Text}.output').");
                    return null;
                }

                var sepToken = Advance(); // consume '.' or '::'
                if (IsAtEnd)
                {
                    AddError(
                        ExpressionDiagnosticCodes.IncompleteExpression,
                        $"Incomplete node output reference: expected output identifier after '{identToken.Text}.{nodeIdToken.Text}.' at position {sepToken.Position}.");
                    return null;
                }

                if (Current.Kind != ExpressionTokenKind.Identifier)
                {
                    AddError(
                        ExpressionDiagnosticCodes.InvalidExpressionIdentifier,
                        $"Expected a valid output port identifier after '{identToken.Text}.{nodeIdToken.Text}.' at position {Current.Position}.");
                    return null;
                }

                var outputNameToken = Advance();
                if (Current.Kind == ExpressionTokenKind.OpenParen)
                {
                    AddError(
                        ExpressionDiagnosticCodes.UnexpectedExpressionToken,
                        $"Method invocation '{identToken.Text}.{nodeIdToken.Text}.{outputNameToken.Text}(...)' at position {outputNameToken.Position} is not allowed in automation expressions.");
                    return null;
                }

                return new NodeOutputReferenceExpression(nodeIdToken.Text, outputNameToken.Text);
            }

            return new VariableReferenceExpression(identToken.Text);
        }

        private bool IsMissingRightOperand() =>
            IsAtEnd || Current.Kind == ExpressionTokenKind.CloseParen;
    }
}
