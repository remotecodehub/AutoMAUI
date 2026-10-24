using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionTypeCheckerTests
{
    private static (AutomationTypeRegistry Registry, AutomationGraphDocument Graph) CreateTestEnvironment()
    {
        var registry = new AutomationTypeRegistry();

        registry.RegisterVariable("BatchSize", AutomationTypeDescriptor.Integer);
        registry.RegisterVariable("LargeCount", AutomationTypeDescriptor.Long);
        registry.RegisterVariable("DiscountRate", AutomationTypeDescriptor.Double);
        registry.RegisterVariable("IsApproved", AutomationTypeDescriptor.Boolean);
        registry.RegisterVariable("CustomerName", AutomationTypeDescriptor.String);
        registry.RegisterVariable("CreatedAt", AutomationTypeDescriptor.DateTime);
        registry.RegisterVariable("UpdatedAt", AutomationTypeDescriptor.DateTime);
        registry.RegisterVariable("OptionalNotes", AutomationTypeDescriptor.NullableString);
        registry.RegisterVariable("OptionalLimit", AutomationTypeDescriptor.NullableInteger);
        registry.RegisterVariable("OptionalFlag", AutomationTypeDescriptor.NullableBoolean);
        registry.RegisterVariable("DynamicPayload", AutomationTypeDescriptor.Object);
        registry.RegisterVariable("Tags", AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String));

        registry.RegisterStructuredType(new StructuredTypeDescriptor(
            "Billing",
            "Customer",
            "1.0",
            properties: new[]
            {
                new StructuredTypePropertyDescriptor("Id", AutomationTypeDescriptor.String),
                new StructuredTypePropertyDescriptor("Country", AutomationTypeDescriptor.String),
                new StructuredTypePropertyDescriptor("CreditScore", AutomationTypeDescriptor.Integer),
                new StructuredTypePropertyDescriptor("IsVip", AutomationTypeDescriptor.Boolean),
                new StructuredTypePropertyDescriptor("MiddleName", AutomationTypeDescriptor.NullableString, isRequired: false)
            }));

        var customerType = AutomationTypeDescriptor.Structured("Billing", "Customer");
        var nullableCustomerType = AutomationTypeDescriptor.Structured("Billing", "Customer", isNullable: true);

        registry.RegisterStructuredType(new StructuredTypeDescriptor(
            "Billing",
            "Invoice",
            "1.0",
            properties: new[]
            {
                new StructuredTypePropertyDescriptor("InvoiceId", AutomationTypeDescriptor.String),
                new StructuredTypePropertyDescriptor("Total", AutomationTypeDescriptor.Double),
                new StructuredTypePropertyDescriptor("ItemCount", AutomationTypeDescriptor.Integer),
                new StructuredTypePropertyDescriptor("IsPaid", AutomationTypeDescriptor.Boolean),
                new StructuredTypePropertyDescriptor("Customer", customerType),
                new StructuredTypePropertyDescriptor("BackupContact", nullableCustomerType, isRequired: false),
                new StructuredTypePropertyDescriptor("LineItemIds", AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String))
            }));

        var invoiceType = AutomationTypeDescriptor.Structured("Billing", "Invoice");
        registry.RegisterVariable("CurrentInvoice", invoiceType);
        registry.RegisterVariable("NullableInvoice", invoiceType.WithNullability(true));
        registry.RegisterVariable("UnregisteredStructVar", AutomationTypeDescriptor.Structured("UnknownSvc", "MissingType"));

        registry.RegisterService(new ServiceDescriptor(
            "BillingService",
            "Billing Service",
            Actions: new[]
            {
                new ActionDescriptor(
                    "FetchInvoice",
                    Parameters: new[] { new ParameterDescriptor("id", new PublicTypeDescriptor("string")) },
                    Output: new OutputDescriptor("invoice", new PublicTypeDescriptor("service/Billing/Invoice"))),
                new ActionDescriptor(
                    "SendReceipt",
                    Parameters: Array.Empty<ParameterDescriptor>(),
                    Output: null)
            },
            Properties: new[]
            {
                new PropertyDescriptor("TaxRate", new PublicTypeDescriptor("double"))
            }));

        var graph = new AutomationGraphDocument
        {
            Id = "billing_flow",
            FormatVersion = "0.1",
            Nodes = new[]
            {
                new AutomationGraphNode
                {
                    Id = "fetch_invoice",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("BillingService", "FetchInvoice")
                },
                new AutomationGraphNode
                {
                    Id = "void_action",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("BillingService", "SendReceipt")
                },
                new AutomationGraphNode
                {
                    Id = "explicit_node",
                    Kind = GraphNodeKinds.Action,
                    Service = new GraphServiceReference("CustomSvc", "Run"),
                    Outputs = new Dictionary<string, AutomationTypeDescriptor>
                    {
                        ["invoiceOut"] = invoiceType,
                        ["statusText"] = AutomationTypeDescriptor.String
                    }
                },
                new AutomationGraphNode
                {
                    Id = "tax_prop",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference("TaxRate", "BillingService")
                },
                new AutomationGraphNode
                {
                    Id = "hinted_prop",
                    Kind = GraphNodeKinds.Property,
                    Property = new GraphPropertyReference("MaxRetries", "UnregSvc", typeHint: "int")
                },
                new AutomationGraphNode
                {
                    Id = "read_local_var",
                    Kind = GraphNodeKinds.VariableRead,
                    Variable = new GraphVariableReference("GraphLocalCounter", typeHint: "int")
                },
                new AutomationGraphNode
                {
                    Id = "seq_step",
                    Kind = GraphNodeKinds.Sequence
                }
            }
        };

        return (registry, graph);
    }

    [Theory]
    [InlineData("10 + 20", "int")]
    [InlineData("10 + 20L", "long")]
    [InlineData("10 + 2.5", "double")]
    [InlineData("20L * 2.5", "double")]
    [InlineData("BatchSize * 2 + 5", "int")]
    [InlineData("BatchSize + LargeCount", "long")]
    [InlineData("BatchSize * DiscountRate", "double")]
    [InlineData("\"Hello \" + CustomerName", "string")]
    [InlineData("-BatchSize", "int")]
    [InlineData("+DiscountRate", "double")]
    [InlineData("!IsApproved", "bool")]
    [InlineData("BatchSize > 10 && IsApproved", "bool")]
    [InlineData("CreatedAt < UpdatedAt", "bool")]
    [InlineData("OptionalNotes == null", "bool")]
    [InlineData("null != OptionalLimit", "bool")]
    [InlineData("null == null", "bool")]
    [InlineData("OptionalLimit == BatchSize", "bool")]
    [InlineData("CurrentInvoice.Total >= 100.0 && CurrentInvoice.Customer.Country == \"BR\"", "bool")]
    [InlineData("CurrentInvoice.Customer.CreditScore", "int")]
    [InlineData("node.fetch_invoice.invoice.Total", "double")]
    [InlineData("@fetch_invoice.invoice.Customer.IsVip", "bool")]
    [InlineData("fetch_invoice::invoice.ItemCount", "int")]
    [InlineData("fetch_invoice.invoice.Customer.Country", "string")]
    [InlineData("fetch_invoice.Total", "double")]
    [InlineData("explicit_node.invoiceOut.Total", "double")]
    [InlineData("node.explicit_node.statusText", "string")]
    [InlineData("node.tax_prop.value", "double")]
    [InlineData("node.hinted_prop.output", "int")]
    [InlineData("GraphLocalCounter + 1", "int")]
    [InlineData("node.read_local_var.value + 1", "int")]
    public void Validate_ValidTypedExpressions_InfersExpectedAutomationType(string expr, string expectedTypeId)
    {
        var (registry, graph) = CreateTestEnvironment();
        var options = new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph
        };

        var result = ExpressionTypeChecker.Validate(expr, options);
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics));
        Assert.NotNull(result.InferredType);
        Assert.Equal(expectedTypeId, result.InferredType!.TypeId);
    }

    [Theory]
    [InlineData("UndeclaredVar > 0", ExpressionDiagnosticCodes.UnknownVariableReference)]
    [InlineData("$MissingVar == 1", ExpressionDiagnosticCodes.UnknownVariableReference)]
    [InlineData("var.MissingVar", ExpressionDiagnosticCodes.UnknownVariableReference)]
    [InlineData("node.nonexistent_node.output", ExpressionDiagnosticCodes.UnknownNodeReference)]
    [InlineData("@nonexistent_node.output", ExpressionDiagnosticCodes.UnknownNodeReference)]
    [InlineData("nonexistent_node::output", ExpressionDiagnosticCodes.UnknownNodeReference)]
    [InlineData("fetch_invoice", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.fetch_invoice.wrongPort", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.void_action.output", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.explicit_node.missingPort", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.tax_prop.wrongPort", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.read_local_var.wrongPort", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("node.seq_step.output", ExpressionDiagnosticCodes.UnknownOutputReference)]
    [InlineData("CurrentInvoice.NonExistentProp", ExpressionDiagnosticCodes.UnknownPropertyReference)]
    [InlineData("CurrentInvoice.Customer.NonExistentProp", ExpressionDiagnosticCodes.UnknownPropertyReference)]
    [InlineData("UnregisteredStructVar.SomeProp", ExpressionDiagnosticCodes.UnresolvedExpressionReference)]
    [InlineData("BatchSize.SomeProp", ExpressionDiagnosticCodes.InvalidPropertyAccessTarget)]
    [InlineData("CustomerName.Length", ExpressionDiagnosticCodes.InvalidPropertyAccessTarget)]
    [InlineData("Tags.Count", ExpressionDiagnosticCodes.InvalidPropertyAccessTarget)]
    [InlineData("DynamicPayload.SomeField", ExpressionDiagnosticCodes.InvalidPropertyAccessTarget)]
    [InlineData("!BatchSize", ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("-IsApproved", ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("+CustomerName", ExpressionDiagnosticCodes.IncompatibleExpressionOperator)]
    [InlineData("10 + true", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("\"abc\" - 1", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("\"abc\" + 10", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("\"abc\" < 10", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("\"abc\" < \"def\"", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("true && 1", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("BatchSize || IsApproved", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("10 == \"10\"", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("IsApproved == 1", ExpressionDiagnosticCodes.IncompatibleExpressionOperands)]
    [InlineData("OptionalLimit + 1", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("OptionalLimit > 0", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("OptionalFlag && IsApproved", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("!OptionalFlag", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("-OptionalLimit", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("NullableInvoice.Total", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("CurrentInvoice.BackupContact.Country", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("BatchSize == null", ExpressionDiagnosticCodes.IncompatibleExpressionNullability)]
    [InlineData("10 / 0", ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("10 % 0", ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("10.0 / (0.0)", ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    [InlineData("10 / -0", ExpressionDiagnosticCodes.ExpressionDivisionByZero)]
    public void Validate_InvalidTypedExpressions_EmitsExpectedDiagnosticCode(string expr, string expectedCode)
    {
        var (registry, graph) = CreateTestEnvironment();
        var options = new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph
        };

        var result = ExpressionTypeChecker.Validate(expr, options);
        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == expectedCode);
    }

    [Fact]
    public void Validate_ExpectedResultType_ChecksAssignabilityAndNullability()
    {
        var (registry, graph) = CreateTestEnvironment();

        // Expecting bool, got int -> EXP020 UnsupportedExpressionConversion
        var intAsBool = ExpressionTypeChecker.Validate("BatchSize + 10", new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph,
            ExpectedResultType = AutomationTypeDescriptor.Boolean
        });
        Assert.False(intAsBool.IsValid);
        Assert.Contains(intAsBool.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.UnsupportedExpressionConversion);

        // Expecting non-nullable bool, got bool? -> EXP019 IncompatibleExpressionNullability
        var nullableBoolAsBool = ExpressionTypeChecker.Validate("OptionalFlag", new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph,
            ExpectedResultType = AutomationTypeDescriptor.Boolean
        });
        Assert.False(nullableBoolAsBool.IsValid);
        Assert.Contains(nullableBoolAsBool.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.IncompatibleExpressionNullability);

        // Expecting non-nullable string, got null -> EXP019 IncompatibleExpressionNullability
        var nullAsString = ExpressionTypeChecker.Validate("null", new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph,
            ExpectedResultType = AutomationTypeDescriptor.String
        });
        Assert.False(nullAsString.IsValid);
        Assert.Contains(nullAsString.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.IncompatibleExpressionNullability);

        // Expecting double, got int -> valid via implicit widening (int -> double)
        var intAsDouble = ExpressionTypeChecker.Validate("BatchSize", new ExpressionValidationOptions
        {
            TypeRegistry = registry,
            GraphDocument = graph,
            ExpectedResultType = AutomationTypeDescriptor.Double
        });
        Assert.True(intAsDouble.IsValid);
    }

    [Fact]
    public void Validate_DirectAstEdgeCases_CoversVoidAndInvalidProgrammaticAstNodes()
    {
        var (registry, _) = CreateTestEnvironment();
        registry.RegisterVariable("VoidVar", AutomationTypeDescriptor.Void);

        // Variable with void type
        var voidVarRes = ExpressionTypeChecker.Validate("VoidVar", new ExpressionValidationOptions { TypeRegistry = registry });
        Assert.False(voidVarRes.IsValid);
        Assert.Contains(voidVarRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidSemanticExpression);

        // Programmatically constructed invalid AST nodes (e.g. invalid identifiers, void literals, non-null NullLiteral)
        var badNullLit = new LiteralExpression("not-null", AutomationTypeDescriptor.Null);
        var badNullRes = ExpressionTypeChecker.Validate(badNullLit);
        Assert.False(badNullRes.IsValid);
        Assert.Contains(badNullRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionLiteral);

        var voidLit = new LiteralExpression(null, AutomationTypeDescriptor.Void);
        var voidLitRes = ExpressionTypeChecker.Validate(voidLit);
        Assert.False(voidLitRes.IsValid);
        Assert.Contains(voidLitRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionLiteral);

        var clrLit = new LiteralExpression(1, AutomationTypeDescriptor.Unknown("System.Int32, mscorlib"));
        var clrLitRes = ExpressionTypeChecker.Validate(clrLit);
        Assert.False(clrLitRes.IsValid);
        Assert.Contains(clrLitRes.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionLiteral);

        var badVarAst = new VariableReferenceExpression("123bad");
        Assert.Contains(
            ExpressionTypeChecker.Validate(badVarAst).Diagnostics,
            d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionIdentifier);

        var badNodeAst = new NodeOutputReferenceExpression("123bad", "out");
        Assert.Contains(
            ExpressionTypeChecker.Validate(badNodeAst).Diagnostics,
            d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionIdentifier);

        var badOutAst = new NodeOutputReferenceExpression("n1", "123bad");
        Assert.Contains(
            ExpressionTypeChecker.Validate(badOutAst).Diagnostics,
            d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionIdentifier);

        var badPropAst = new PropertyAccessExpression(new VariableReferenceExpression("Order"), "123bad");
        Assert.Contains(
            ExpressionTypeChecker.Validate(badPropAst).Diagnostics,
            d => d.Code == ExpressionDiagnosticCodes.InvalidExpressionIdentifier);

        // Node reference when GraphDocument is null and RequireKnownNodes is true vs false
        var validNodeAst = new NodeOutputReferenceExpression("n1", "out");
        var noGraphStrict = ExpressionTypeChecker.Validate(validNodeAst, new ExpressionValidationOptions { RequireKnownNodes = true });
        Assert.False(noGraphStrict.IsValid);
        Assert.Contains(noGraphStrict.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.UnknownNodeReference);

        var noGraphPermissive = ExpressionTypeChecker.Validate(validNodeAst, new ExpressionValidationOptions { RequireKnownNodes = false });
        Assert.True(noGraphPermissive.IsValid);
        Assert.Equal(AutomationTypeDescriptor.Object, noGraphPermissive.InferredType);
    }
}
