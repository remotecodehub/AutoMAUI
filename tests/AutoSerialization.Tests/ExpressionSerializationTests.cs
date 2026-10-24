using System.Text.Json;
using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionSerializationTests
{
    [Theory]
    [InlineData("\"hello\\n\\\"world\\\"\\t\\\\\"", "\"hello\\n\\\"world\\\"\\t\\\\\"")]
    [InlineData("42", "42")]
    [InlineData("5000000000L", "5000000000L")]
    [InlineData("3.14", "3.14")]
    [InlineData("10.0", "10.0")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("null", "null")]
    [InlineData("$BatchSize", "BatchSize")]
    [InlineData("var.BatchSize", "BatchSize")]
    [InlineData("@fetch_invoice.invoice", "node.fetch_invoice.invoice")]
    [InlineData("fetch_invoice::invoice.Total", "node.fetch_invoice.invoice.Total")]
    [InlineData("Order.Customer.Country == \"BR\" && (Order.Total >= 100.0 || !Order.IsDraft)", "Order.Customer.Country == \"BR\" && (Order.Total >= 100.0 || !Order.IsDraft)")]
    [InlineData("10 - (3 - 2)", "10 - (3 - 2)")]
    [InlineData("(1 + 2) * 3", "(1 + 2) * 3")]
    [InlineData("- -5", "- -5")]
    [InlineData("+ +5", "+ +5")]
    public void FormatCanonical_And_JsonRoundTrip_PreserveSemanticEquivalence(
        string inputExpression,
        string expectedCanonical)
    {
        var parseRes = ExpressionParser.Parse(inputExpression);
        Assert.True(parseRes.IsValid);
        var ast = parseRes.Expression!;

        // 1. Canonical textual formatting
        string canonical = ExpressionSerializer.FormatCanonical(ast);
        Assert.Equal(expectedCanonical, canonical);
        Assert.Equal(expectedCanonical, ast.ToString());

        // 2. Re-parsing canonical text produces equivalent AST
        var reparsed = ExpressionParser.Parse(canonical);
        Assert.True(reparsed.IsValid);
        Assert.Equal(expectedCanonical, ExpressionSerializer.FormatCanonical(reparsed.Expression!));

        // 3. JSON AST serialization & deserialization round-trip (indented and compact)
        string jsonIndented = ExpressionSerializer.Serialize(ast, indented: true);
        string jsonCompact = ExpressionSerializer.Serialize(ast, indented: false);
        Assert.False(string.IsNullOrWhiteSpace(jsonIndented));
        Assert.False(string.IsNullOrWhiteSpace(jsonCompact));

        var deserialized = ExpressionSerializer.Deserialize(jsonIndented);
        Assert.Equal(expectedCanonical, ExpressionSerializer.FormatCanonical(deserialized));

        var validation = ExpressionSerializer.ValidateSerialized(jsonCompact);
        Assert.True(validation.IsValid);
    }

    [Fact]
    public void Deserialize_SupportsShorthandPropertyNamesAndStringElement()
    {
        // String element directly in JSON
        const string stringJson = "\"Order.Total > 50\"";
        var fromString = ExpressionSerializer.Deserialize(stringJson);
        Assert.Equal("Order.Total > 50", ExpressionSerializer.FormatCanonical(fromString));

        // Shorthand property aliases: "name" for variable, "output" for nodeOutput, "property" for propertyAccess, "inner" for group
        const string aliasJson = """
        {
          "kind": "group",
          "inner": {
            "kind": "binary",
            "operator": "==",
            "left": {
              "kind": "propertyAccess",
              "target": {
                "kind": "nodeOutputReference",
                "nodeId": "step1",
                "output": "res"
              },
              "property": "Code"
            },
            "right": {
              "kind": "variableReference",
              "name": "ExpectedCode"
            }
          }
        }
        """;

        var fromAlias = ExpressionSerializer.Deserialize(aliasJson);
        Assert.Equal("(node.step1.res.Code == ExpectedCode)", ExpressionSerializer.FormatCanonical(fromAlias));
    }

    [Theory]
    [InlineData(null, ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("{not valid json", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("12345", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("{}", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": 123}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "unknownKind"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "System.Int32, mscorlib", "value": 1}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "unknownType", "value": 1}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "int"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "null", "value": 123}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "string", "value": 123}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "int", "value": "notAnInt"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "long", "value": "notALong"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "double", "value": "notADouble"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "bool", "value": "notABool"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "literal", "type": "void", "value": null}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "variable"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "variable", "variableName": "123invalid"}""", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("""{"kind": "nodeOutput"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "nodeOutput", "nodeId": "n1"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "nodeOutput", "nodeId": "123bad", "outputName": "out"}""", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("""{"kind": "nodeOutput", "nodeId": "n1", "outputName": "123bad"}""", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("""{"kind": "propertyAccess", "propertyName": "P"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "propertyAccess", "target": {"kind": "variable", "variableName": "V"}}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "propertyAccess", "target": {"kind": "variable", "variableName": "V"}, "propertyName": "123bad"}""", ExpressionDiagnosticCodes.InvalidExpressionIdentifier)]
    [InlineData("""{"kind": "unary"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "unary", "operator": "~", "operand": {"kind": "literal", "type": "int", "value": 1}}""", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("""{"kind": "unary", "operator": "!"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "binary"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "binary", "operator": "???"}""", ExpressionDiagnosticCodes.UnknownExpressionOperator)]
    [InlineData("""{"kind": "binary", "operator": "+"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "binary", "operator": "+", "left": {"kind": "literal", "type": "int", "value": 1}}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("""{"kind": "group"}""", ExpressionDiagnosticCodes.InvalidSerializedExpression)]
    [InlineData("\"10 + * 5\"", ExpressionDiagnosticCodes.UnexpectedExpressionToken)]
    public void TryDeserialize_And_ValidateSerialized_RejectInvalidJsonWithStructuredDiagnostics(
        string? invalidJson,
        string expectedDiagnosticCode)
    {
        bool ok = ExpressionSerializer.TryDeserialize(invalidJson, out var expr, out var diagnostics, "expr.json");
        Assert.False(ok);
        Assert.Null(expr);
        Assert.Contains(diagnostics, d => d.Code == expectedDiagnosticCode);

        var valResult = ExpressionSerializer.ValidateSerialized(invalidJson, "expr.json");
        Assert.False(valResult.IsValid);
        Assert.Contains(valResult.Errors, e => e.Code == expectedDiagnosticCode);

        if (invalidJson is not null)
        {
            Assert.Throws<JsonException>(() => ExpressionSerializer.Deserialize(invalidJson));
        }
    }
}

