using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionEvaluatorTests
{
    private static ExpressionEvaluationContext CreateSampleContext()
    {
        var customer = new ExpressionStructuredValue("Billing", "Customer")
            .SetProperty("Id", "CUST-01")
            .SetProperty("Country", "BR")
            .SetProperty("CreditScore", 780)
            .SetProperty("IsVip", true)
            .SetProperty("MiddleName", null, AutomationTypeDescriptor.NullableString);

        var invoice = new ExpressionStructuredValue("Billing", "Invoice")
            .SetProperty("InvoiceId", "INV-2026-001")
            .SetProperty("Total", 1250.50)
            .SetProperty("ItemCount", 5)
            .SetProperty("IsPaid", false)
            .SetProperty("Customer", ExpressionValue.FromStructured(customer));

        var context = new ExpressionEvaluationContext()
            .SetVariable("BatchSize", 10)
            .SetVariable("LargeCount", 5_000_000_000L)
            .SetVariable("DiscountRate", 0.15)
            .SetVariable("IsApproved", true)
            .SetVariable("CustomerName", "Alice")
            .SetVariable("CreatedAt", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))
            .SetVariable("UpdatedAt", new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero))
            .SetVariable("OptionalNotes", null, AutomationTypeDescriptor.NullableString)
            .SetVariable("ZeroDivisor", 0)
            .SetVariable("MaxInt", int.MaxValue)
            .SetVariable("MinInt", int.MinValue)
            .SetVariable("MaxLong", long.MaxValue)
            .SetVariable("MinLong", long.MinValue)
            .SetVariable("CurrentInvoice", ExpressionValue.FromStructured(invoice))
            .SetVariable("NullInvoice", ExpressionValue.FromStructured(null, AutomationTypeDescriptor.Structured("Billing", "Invoice", isNullable: true)))
            .SetVariable("RawDictObj", new Dictionary<string, object?> { ["Code"] = "OK", ["Count"] = 3 })
            .SetVariable("TypedDictObj", new Dictionary<string, ExpressionValue> { ["Status"] = ExpressionValue.FromInt(200) })
            .SetNodeOutput("fetch_invoice", "invoice", ExpressionValue.FromStructured(invoice))
            .SetNodeOutput("single_out_node", "output", ExpressionValue.FromStructured(invoice))
            .SetNodeOutput("calc_tax", "amount", 187.575);

        return context;
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-42", -42)]
    [InlineData("+42", 42)]
    [InlineData("10 + 20 * 3", 70)]
    [InlineData("(10 + 20) * 3", 90)]
    [InlineData("100 - 30 - 10", 60)]
    [InlineData("100 / 10 / 2", 5)]
    [InlineData("17 % 5", 2)]
    [InlineData("10L + 5", 15L)]
    [InlineData("100L - 40L", 60L)]
    [InlineData("20L * 3L", 60L)]
    [InlineData("100L / 4L", 25L)]
    [InlineData("17L % 5L", 2L)]
    [InlineData("-10L", -10L)]
    [InlineData("+10L", 10L)]
    [InlineData("10 + 2.5", 12.5)]
    [InlineData("10.0 - 2.5", 7.5)]
    [InlineData("4.0 * 2.5", 10.0)]
    [InlineData("10.0 / 4.0", 2.5)]
    [InlineData("10.5 % 3.0", 1.5)]
    [InlineData("-2.5", -2.5)]
    [InlineData("+2.5", 2.5)]
    [InlineData("\"Hello, \" + CustomerName + \"!\"", "Hello, Alice!")]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("!false", true)]
    [InlineData("!!true", true)]
    [InlineData("10 == 10", true)]
    [InlineData("10 == 10L", true)]
    [InlineData("10 == 10.0", true)]
    [InlineData("10 != 20", true)]
    [InlineData("\"BR\" == \"BR\"", true)]
    [InlineData("\"BR\" != \"US\"", true)]
    [InlineData("true == true", true)]
    [InlineData("true != false", true)]
    [InlineData("null == null", true)]
    [InlineData("OptionalNotes == null", true)]
    [InlineData("CustomerName != null", true)]
    [InlineData("10 < 20", true)]
    [InlineData("20 <= 20", true)]
    [InlineData("25L > 20", true)]
    [InlineData("20.0 >= 20", true)]
    [InlineData("CreatedAt < UpdatedAt", true)]
    [InlineData("CreatedAt == CreatedAt", true)]
    [InlineData("BatchSize * 2 == 20 && IsApproved", true)]
    [InlineData("CurrentInvoice.Total > 1000.0 && !CurrentInvoice.IsPaid", true)]
    [InlineData("CurrentInvoice.Customer.Country == \"BR\" && CurrentInvoice.Customer.IsVip", true)]
    [InlineData("node.fetch_invoice.invoice.Total + node.calc_tax.amount", 1438.075)]
    [InlineData("@fetch_invoice.invoice.Customer.CreditScore >= 750", true)]
    [InlineData("fetch_invoice::invoice.InvoiceId", "INV-2026-001")]
    [InlineData("fetch_invoice.invoice.ItemCount", 5)]
    [InlineData("single_out_node.Total", 1250.50)]
    [InlineData("RawDictObj.Code", "OK")]
    [InlineData("TypedDictObj.Status", 200)]
    public void Evaluate_ValidExpressions_ReturnsDeterministicValue(string expr, object expectedValue)
    {
        var context = CreateSampleContext();
        var result = ExpressionEvaluator.Evaluate(expr, context);

        Assert.True(result.IsSuccess, string.Join("; ", result.Diagnostics));
        Assert.Equal(ExpressionEvaluationFailureKind.None, result.FailureKind);
        Assert.Equal(expectedValue, result.Value);
    }

    [Fact]
    public void Evaluate_NullLiteral_ReturnsNullTypedValue()
    {
        var result = ExpressionEvaluator.Evaluate("null");
        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(AutomationTypeDescriptor.Null, result.ValueType);
    }

    [Fact]
    public void Evaluate_LogicalShortCircuit_DoesNotEvaluateRightSideWhenShortCircuited()
    {
        var context = CreateSampleContext();

        // NullInvoice != null is false -> right side NullInvoice.Total > 0 is NOT evaluated, avoiding NullReference!
        var andResult = ExpressionEvaluator.Evaluate(
            "NullInvoice != null && NullInvoice.Total > 0",
            context);
        Assert.True(andResult.IsSuccess);
        Assert.Equal(false, andResult.Value);

        // NullInvoice == null is true -> right side NullInvoice.Total == 0 is NOT evaluated, avoiding NullReference!
        var orResult = ExpressionEvaluator.Evaluate(
            "NullInvoice == null || NullInvoice.Total == 0",
            context);
        Assert.True(orResult.IsSuccess);
        Assert.Equal(true, orResult.Value);
    }

    [Theory]
    [InlineData("MissingVariable + 1", ExpressionEvaluationFailureKind.ContextValueNotFound, ExpressionDiagnosticCodes.EvaluationContextValueNotFound)]
    [InlineData("node.missing_node.output", ExpressionEvaluationFailureKind.ContextValueNotFound, ExpressionDiagnosticCodes.EvaluationContextValueNotFound)]
    [InlineData("CurrentInvoice.MissingProp", ExpressionEvaluationFailureKind.ContextValueNotFound, ExpressionDiagnosticCodes.EvaluationContextValueNotFound)]
    [InlineData("NullInvoice.Total", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("CurrentInvoice.Customer.MiddleName.Length", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("!OptionalNotes", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("OptionalNotes + \"x\"", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("OptionalNotes < \"x\"", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("OptionalNotes && true", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("true && OptionalNotes", ExpressionEvaluationFailureKind.NullReference, ExpressionDiagnosticCodes.EvaluationNullReference)]
    [InlineData("10 / ZeroDivisor", ExpressionEvaluationFailureKind.DivisionByZero, ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("10 % ZeroDivisor", ExpressionEvaluationFailureKind.DivisionByZero, ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("10.0 / 0.0", ExpressionEvaluationFailureKind.DivisionByZero, ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("BatchSize.SomeProp", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.InvalidPropertyAccessTarget)]
    [InlineData("!BatchSize", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("-IsApproved", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("+IsApproved", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("BatchSize && IsApproved", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("IsApproved && BatchSize", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("BatchSize == CustomerName", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("CustomerName < \"Z\"", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("CustomerName - \"A\"", ExpressionEvaluationFailureKind.TypeError, ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("MaxInt + 1", ExpressionEvaluationFailureKind.EvaluationError, ExpressionDiagnosticCodes.EvaluationFailed)]
    [InlineData("-MinInt", ExpressionEvaluationFailureKind.EvaluationError, ExpressionDiagnosticCodes.EvaluationFailed)]
    [InlineData("MaxLong + 1L", ExpressionEvaluationFailureKind.EvaluationError, ExpressionDiagnosticCodes.EvaluationFailed)]
    [InlineData("-MinLong", ExpressionEvaluationFailureKind.EvaluationError, ExpressionDiagnosticCodes.EvaluationFailed)]
    [InlineData("10 + * 5", ExpressionEvaluationFailureKind.SyntaxError, ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    public void Evaluate_FailureCases_ReturnsStructuredFailureWithoutUnhandledExceptions(
        string expr,
        ExpressionEvaluationFailureKind expectedKind,
        string expectedDiagnosticCode)
    {
        var context = CreateSampleContext();
        var result = ExpressionEvaluator.Evaluate(expr, context);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(expectedKind, result.FailureKind);
        Assert.Contains(result.Diagnostics, d => d.Code == expectedDiagnosticCode);
    }

    [Fact]
    public void Evaluate_WithValidationOptions_RunsStaticTypeCheckBeforeEvaluation()
    {
        var context = CreateSampleContext();
        var registry = new AutomationTypeRegistry();
        registry.RegisterVariable("BatchSize", AutomationTypeDescriptor.Integer);

        // Undeclared variable rejected by static type check before context lookup
        var undeclared = ExpressionEvaluator.Evaluate(
            "CustomerName == \"Alice\"",
            context,
            new ExpressionValidationOptions { TypeRegistry = registry });
        Assert.False(undeclared.IsSuccess);
        Assert.Equal(ExpressionEvaluationFailureKind.TypeError, undeclared.FailureKind);
        Assert.Contains(undeclared.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.UnknownVariableReference);

        // Division by constant zero rejected with DivisionByZero failure kind
        var divZero = ExpressionEvaluator.Evaluate(
            "BatchSize / 0",
            context,
            new ExpressionValidationOptions { TypeRegistry = registry });
        Assert.False(divZero.IsSuccess);
        Assert.Equal(ExpressionEvaluationFailureKind.DivisionByZero, divZero.FailureKind);
        Assert.Contains(divZero.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.ExpressionDivisionByZero);

        // Validated evaluation succeeds when types match
        var ok = ExpressionEvaluator.Evaluate(
            "BatchSize * 3",
            context,
            new ExpressionValidationOptions { TypeRegistry = registry });
        Assert.True(ok.IsSuccess);
        Assert.Equal(30, ok.Value);
    }

    [Fact]
    public void ExpressionValue_HelperFactories_CoverAllSupportedValueShapes()
    {
        Assert.True(ExpressionValue.FromString(null).IsNull);
        Assert.Equal("abc", ExpressionValue.FromString("abc").Value);
        Assert.Equal(10, ExpressionValue.FromInt(10).Value);
        Assert.Equal(10L, ExpressionValue.FromLong(10L).Value);
        Assert.Equal(1.5, ExpressionValue.FromDouble(1.5).Value);
        Assert.Equal(true, ExpressionValue.FromBool(true).Value);

        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now, ExpressionValue.FromDateTime(now).Value);

        var col = ExpressionValue.FromCollection(
            new[] { ExpressionValue.FromInt(1), ExpressionValue.FromInt(2) },
            AutomationTypeDescriptor.Integer);
        Assert.Equal(AutomationTypeKind.Collection, col.Type.Kind);

        Assert.Equal(1.5, ExpressionValue.FromObject(1.5f).Value);
        Assert.Equal(2.5, ExpressionValue.FromObject(2.5m).Value);
        Assert.Equal(AutomationTypeDescriptor.DateTime, ExpressionValue.FromObject(DateTime.UtcNow).Type);
        Assert.Equal(AutomationTypeDescriptor.Binary, ExpressionValue.FromObject(new byte[] { 1, 2 }).Type);

        var existing = ExpressionValue.FromInt(7);
        Assert.Same(existing, ExpressionValue.FromObject(existing));
        Assert.Equal(AutomationTypeDescriptor.Long, ExpressionValue.FromObject(existing, AutomationTypeDescriptor.Long).Type);
        Assert.True(ExpressionValue.FromObject(null, AutomationTypeDescriptor.Integer).Type.IsNullable);

        // Cover AST node Kind properties and ToString() on all node types
        var lit = LiteralExpression.Int(1);
        var varNode = new VariableReferenceExpression("v");
        var nodeOut = new NodeOutputReferenceExpression("n", "o");
        var propNode = new PropertyAccessExpression(varNode, "p");
        var unaryNode = new UnaryExpression(ExpressionUnaryOperator.Plus, lit);
        var binNode = new BinaryExpression(ExpressionBinaryOperator.Add, lit, lit);
        var grpNode = new GroupExpression(binNode);

        Assert.Equal(ExpressionNodeKind.Literal, lit.Kind);
        Assert.Equal(ExpressionNodeKind.VariableReference, varNode.Kind);
        Assert.Equal(ExpressionNodeKind.NodeOutputReference, nodeOut.Kind);
        Assert.Equal(ExpressionNodeKind.PropertyAccess, propNode.Kind);
        Assert.Equal(ExpressionNodeKind.Unary, unaryNode.Kind);
        Assert.Equal(ExpressionNodeKind.Binary, binNode.Kind);
        Assert.Equal(ExpressionNodeKind.Group, grpNode.Kind);

        Assert.Equal("v", varNode.ToString());
        Assert.Equal("node.n.o", nodeOut.ToString());
        Assert.Equal("v.p", propNode.ToString());
        Assert.Equal("+1", unaryNode.ToString());
        Assert.Equal("1 + 1", binNode.ToString());
        Assert.Equal("(1 + 1)", grpNode.ToString());

        // Cover all operator parse/symbol branches
        foreach (var uOp in Enum.GetValues<ExpressionUnaryOperator>())
        {
            string sym = uOp.ToSymbol();
            Assert.True(ExpressionOperators.TryParseUnaryOperator(sym, out var parsedU));
            Assert.Equal(uOp, parsedU);
        }
        foreach (var bOp in Enum.GetValues<ExpressionBinaryOperator>())
        {
            string sym = bOp.ToSymbol();
            Assert.True(ExpressionOperators.TryParseBinaryOperator(sym, out var parsedB));
            Assert.Equal(bOp, parsedB);
            string json = ExpressionSerializer.Serialize(new BinaryExpression(bOp, lit, lit), indented: false);
            var roundTripped = Assert.IsType<BinaryExpression>(ExpressionSerializer.Deserialize(json));
            Assert.Equal(bOp, roundTripped.Operator);
        }
    }
}
