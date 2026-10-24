using AutoCore;
using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionLexerAndParserTests
{
    [Fact]
    public void Parse_Literals_ProducesExpectedAstNodesAndTypes()
    {
        // String literal with escapes
        var strRes = ExpressionParser.Parse("\"hello\\n\\\"world\\\"\\t\\\\\\r\\0\"");
        Assert.True(strRes.IsValid);
        var strLit = Assert.IsType<LiteralExpression>(strRes.Expression);
        Assert.Equal("hello\n\"world\"\t\\\r\0", strLit.Value);
        Assert.Equal(AutomationTypeDescriptor.String, strLit.LiteralType);

        // Int literal
        var intRes = ExpressionParser.Parse("42");
        Assert.True(intRes.IsValid);
        var intLit = Assert.IsType<LiteralExpression>(intRes.Expression);
        Assert.Equal(42, intLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Integer, intLit.LiteralType);

        // Long literal (with L/l suffix and large 64-bit integer)
        var longSuffixRes = ExpressionParser.Parse("42L");
        Assert.True(longSuffixRes.IsValid);
        var longSuffixLit = Assert.IsType<LiteralExpression>(longSuffixRes.Expression);
        Assert.Equal(42L, longSuffixLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Long, longSuffixLit.LiteralType);

        var longLargeRes = ExpressionParser.Parse("5000000000");
        Assert.True(longLargeRes.IsValid);
        var longLargeLit = Assert.IsType<LiteralExpression>(longLargeRes.Expression);
        Assert.Equal(5000000000L, longLargeLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Long, longLargeLit.LiteralType);

        // Double literals (decimal and scientific notation)
        var dblRes = ExpressionParser.Parse("3.14");
        Assert.True(dblRes.IsValid);
        var dblLit = Assert.IsType<LiteralExpression>(dblRes.Expression);
        Assert.Equal(3.14, (double)dblLit.Value!, 5);
        Assert.Equal(AutomationTypeDescriptor.Double, dblLit.LiteralType);

        var sciRes = ExpressionParser.Parse("2.5e-3");
        Assert.True(sciRes.IsValid);
        var sciLit = Assert.IsType<LiteralExpression>(sciRes.Expression);
        Assert.Equal(0.0025, (double)sciLit.Value!, 6);
        Assert.Equal(AutomationTypeDescriptor.Double, sciLit.LiteralType);

        // Boolean literals
        var trueRes = ExpressionParser.Parse("true");
        Assert.True(trueRes.IsValid);
        var trueLit = Assert.IsType<LiteralExpression>(trueRes.Expression);
        Assert.Equal(true, trueLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Boolean, trueLit.LiteralType);

        var falseRes = ExpressionParser.Parse("false");
        Assert.True(falseRes.IsValid);
        var falseLit = Assert.IsType<LiteralExpression>(falseRes.Expression);
        Assert.Equal(false, falseLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Boolean, falseLit.LiteralType);

        // Null literal
        var nullRes = ExpressionParser.Parse("null");
        Assert.True(nullRes.IsValid);
        var nullLit = Assert.IsType<LiteralExpression>(nullRes.Expression);
        Assert.Null(nullLit.Value);
        Assert.Equal(AutomationTypeDescriptor.Null, nullLit.LiteralType);
    }

    [Theory]
    [InlineData("BatchSize", "BatchSize")]
    [InlineData("$BatchSize", "BatchSize")]
    [InlineData("var.BatchSize", "BatchSize")]
    [InlineData("variable.BatchSize", "BatchSize")]
    [InlineData("variables.BatchSize", "BatchSize")]
    public void Parse_VariableReferences_SupportsAllCanonicalAndExplicitForms(string input, string expectedName)
    {
        Assert.True(ExpressionParser.TryParse(input, out var expr, out var diagnostics));
        Assert.Empty(diagnostics);
        var varRef = Assert.IsType<VariableReferenceExpression>(expr);
        Assert.Equal(expectedName, varRef.VariableName);
    }

    [Theory]
    [InlineData("node.fetch_invoice.invoice", "fetch_invoice", "invoice")]
    [InlineData("nodes.fetch_invoice.invoice", "fetch_invoice", "invoice")]
    [InlineData("node.fetch_invoice::invoice", "fetch_invoice", "invoice")]
    [InlineData("@fetch_invoice.invoice", "fetch_invoice", "invoice")]
    [InlineData("@fetch_invoice::invoice", "fetch_invoice", "invoice")]
    [InlineData("fetch_invoice::invoice", "fetch_invoice", "invoice")]
    public void Parse_NodeOutputReferences_SupportsAllExplicitForms(
        string input,
        string expectedNodeId,
        string expectedOutput)
    {
        var result = ExpressionParser.Parse(input);
        Assert.True(result.IsValid);
        var nodeRef = Assert.IsType<NodeOutputReferenceExpression>(result.Expression);
        Assert.Equal(expectedNodeId, nodeRef.NodeId);
        Assert.Equal(expectedOutput, nodeRef.OutputName);
    }

    [Fact]
    public void Parse_PropertyAccessChaining_BuildsLeftToRightNestedAst()
    {
        // Variable property chain: Order.Customer.Country
        var varChain = ExpressionParser.Parse("Order.Customer.Country");
        Assert.True(varChain.IsValid);
        var countryAccess = Assert.IsType<PropertyAccessExpression>(varChain.Expression);
        Assert.Equal("Country", countryAccess.PropertyName);
        var customerAccess = Assert.IsType<PropertyAccessExpression>(countryAccess.Target);
        Assert.Equal("Customer", customerAccess.PropertyName);
        var orderVar = Assert.IsType<VariableReferenceExpression>(customerAccess.Target);
        Assert.Equal("Order", orderVar.VariableName);

        // Node output property chain: node.fetch_invoice.invoice.Customer.Email
        var nodeChain = ExpressionParser.Parse("node.fetch_invoice.invoice.Customer.Email");
        Assert.True(nodeChain.IsValid);
        var emailAccess = Assert.IsType<PropertyAccessExpression>(nodeChain.Expression);
        Assert.Equal("Email", emailAccess.PropertyName);
        var custAccess2 = Assert.IsType<PropertyAccessExpression>(emailAccess.Target);
        Assert.Equal("Customer", custAccess2.PropertyName);
        var nodeOut = Assert.IsType<NodeOutputReferenceExpression>(custAccess2.Target);
        Assert.Equal("fetch_invoice", nodeOut.NodeId);
        Assert.Equal("invoice", nodeOut.OutputName);
    }

    [Fact]
    public void Parse_OperatorPrecedenceAndAssociativity_MatchesSpecification()
    {
        // 1 + 2 * 3 => 1 + (2 * 3)
        var mulOverAdd = ExpressionParser.Parse("1 + 2 * 3");
        Assert.True(mulOverAdd.IsValid);
        var addBin = Assert.IsType<BinaryExpression>(mulOverAdd.Expression);
        Assert.Equal(ExpressionBinaryOperator.Add, addBin.Operator);
        Assert.IsType<LiteralExpression>(addBin.Left);
        var mulBin = Assert.IsType<BinaryExpression>(addBin.Right);
        Assert.Equal(ExpressionBinaryOperator.Multiply, mulBin.Operator);

        // (1 + 2) * 3 => Group(1 + 2) * 3
        var grouped = ExpressionParser.Parse("(1 + 2) * 3");
        Assert.True(grouped.IsValid);
        var topMul = Assert.IsType<BinaryExpression>(grouped.Expression);
        Assert.Equal(ExpressionBinaryOperator.Multiply, topMul.Operator);
        Assert.IsType<GroupExpression>(topMul.Left);

        // Left-associative subtraction: 10 - 3 - 2 => (10 - 3) - 2
        var subAssoc = ExpressionParser.Parse("10 - 3 - 2");
        Assert.True(subAssoc.IsValid);
        var outerSub = Assert.IsType<BinaryExpression>(subAssoc.Expression);
        Assert.Equal(ExpressionBinaryOperator.Subtract, outerSub.Operator);
        var innerSub = Assert.IsType<BinaryExpression>(outerSub.Left);
        Assert.Equal(ExpressionBinaryOperator.Subtract, innerSub.Operator);
        Assert.Equal(2, ((LiteralExpression)outerSub.Right).Value);

        // Left-associative division & modulo: 100 / 10 % 3 => (100 / 10) % 3
        var divMod = ExpressionParser.Parse("100 / 10 % 3");
        Assert.True(divMod.IsValid);
        var outerMod = Assert.IsType<BinaryExpression>(divMod.Expression);
        Assert.Equal(ExpressionBinaryOperator.Modulo, outerMod.Operator);
        var innerDiv = Assert.IsType<BinaryExpression>(outerMod.Left);
        Assert.Equal(ExpressionBinaryOperator.Divide, innerDiv.Operator);

        // Logical precedence: a || b && c => a || (b && c)
        var logicPrec = ExpressionParser.Parse("a || b && c");
        Assert.True(logicPrec.IsValid);
        var topOr = Assert.IsType<BinaryExpression>(logicPrec.Expression);
        Assert.Equal(ExpressionBinaryOperator.LogicalOr, topOr.Operator);
        var rightAnd = Assert.IsType<BinaryExpression>(topOr.Right);
        Assert.Equal(ExpressionBinaryOperator.LogicalAnd, rightAnd.Operator);

        // Unary binds tighter than binary, postfix '.' binds tighter than unary '!'
        var unaryPostfix = ExpressionParser.Parse("!Order.IsCancelled && +Order.Count >= -10");
        Assert.True(unaryPostfix.IsValid);
        var andExpr = Assert.IsType<BinaryExpression>(unaryPostfix.Expression);
        var notExpr = Assert.IsType<UnaryExpression>(andExpr.Left);
        Assert.Equal(ExpressionUnaryOperator.Not, notExpr.Operator);
        Assert.IsType<PropertyAccessExpression>(notExpr.Operand);

        var cmpExpr = Assert.IsType<BinaryExpression>(andExpr.Right);
        Assert.Equal(ExpressionBinaryOperator.GreaterThanOrEqual, cmpExpr.Operator);
        var plusUnary = Assert.IsType<UnaryExpression>(cmpExpr.Left);
        Assert.Equal(ExpressionUnaryOperator.Plus, plusUnary.Operator);
        var negUnary = Assert.IsType<UnaryExpression>(cmpExpr.Right);
        Assert.Equal(ExpressionUnaryOperator.Negate, negUnary.Operator);
    }

    [Theory]
    [InlineData(null, ExpressionDiagnosticCodes.EmptyExpression)]
    [InlineData("", ExpressionDiagnosticCodes.EmptyExpression)]
    [InlineData("   \t\r\n  ", ExpressionDiagnosticCodes.EmptyExpression)]
    [InlineData("a # b", ExpressionDiagnosticCodes.InvalidExpressionToken)]
    [InlineData("items[0]", ExpressionDiagnosticCodes.InvalidExpressionToken)]
    [InlineData("\"unterminated", ExpressionDiagnosticCodes.UnterminatedStringLiteral)]
    [InlineData("\"line1\nline2\"", ExpressionDiagnosticCodes.UnterminatedStringLiteral)]
    [InlineData("\"trailing\\", ExpressionDiagnosticCodes.UnterminatedStringLiteral)]
    [InlineData("\"invalid\\qescape\"", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("'single_quoted'", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("'unterminated", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("'esc\\'quote'", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData(".5", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("10.", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("10. + 5", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("1.2.3", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("1e", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("1e+abc", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("42abc", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("42Labc", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("3.14f", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("999999999999999999999999999", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("1e500", ExpressionDiagnosticCodes.InvalidExpressionLiteral)]
    [InlineData("$123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("@123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("@node1.123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("node1::123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("var.123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("node.123.out", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("node.n1.123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("Order.123", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("Order.true", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("Order.null", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("List`1", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("a = 1", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a => b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a & b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a | b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a ^ b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("~a", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a ? b : c", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a ?? b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a : b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a ++", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a += 1", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a --", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a -= 1", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a -> b", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a *= 2", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a /= 2", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a %= 2", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a << 1", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("a >> 1", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("(a + b", ExpressionDiagnosticCodes.MissingClosingParenthesis)]
    [InlineData("((x)", ExpressionDiagnosticCodes.MissingClosingParenthesis)]
    [InlineData("a + b)", ExpressionDiagnosticCodes.UnexpectedClosingParenthesis)]
    [InlineData(")", ExpressionDiagnosticCodes.UnexpectedClosingParenthesis)]
    [InlineData("()", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("10 +", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("10 -", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("10 *", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("a &&", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("a ||", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("a ==", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("a <", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("!", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("Order.", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("var.", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("node.", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("node.n1", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("node.n1.", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("@n1", ExpressionDiagnosticCodes.IncompleteExpression)]
    [InlineData("10 20", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("10 + * 5", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("foo()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("Order.GetTotal()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("$fn()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("@n1.out()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("n1::out()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("var.fn()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("node.n1.out()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("(a)()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("new Object()", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    [InlineData("typeof(int)", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    public void Parse_InvalidExpressions_ReturnsExpectedDiagnosticCode(string? input, string expectedCode)
    {
        var result = ExpressionParser.Parse(input, "test.expr");
        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == expectedCode);
    }

    [Fact]
    public void LexerAndParser_EnforceLengthAndDepthLimits()
    {
        // Expression exceeding MaxExpressionLength (8192)
        string hugeExpr = new string('a', ExpressionLexer.MaxExpressionLength + 10);
        var hugeLex = ExpressionLexer.Tokenize(hugeExpr);
        Assert.False(hugeLex.IsValid);
        Assert.Contains(hugeLex.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionToken);

        // Identifier exceeding MaxIdentifierLength (128)
        string longIdent = new string('x', ExpressionLexer.MaxIdentifierLength + 5);
        var longIdentLex = ExpressionLexer.Tokenize(longIdent);
        Assert.False(longIdentLex.IsValid);
        Assert.Contains(longIdentLex.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionIdentifier);

        // Deeply nested parentheses exceeding MaxNestingDepth (64)
        string deepParens = new string('(', 70) + "1" + new string(')', 70);
        var deepRes = ExpressionParser.Parse(deepParens);
        Assert.False(deepRes.IsValid);
        Assert.Contains(deepRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidSemanticExpression);

        // Deeply nested unary operators exceeding MaxNestingDepth (64)
        string deepUnary = new string('!', 70) + "true";
        var deepUnaryRes = ExpressionParser.Parse(deepUnary);
        Assert.False(deepUnaryRes.IsValid);
        Assert.Contains(deepUnaryRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidSemanticExpression);

        // Empty token array passed directly to Parse(tokens)
        var emptyTokensRes = ExpressionParser.Parse(Array.Empty<ExpressionToken>());
        Assert.False(emptyTokensRes.IsValid);
        Assert.Contains(emptyTokensRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.EmptyExpression);
    }
}

