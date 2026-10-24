using System.Reflection;
using Xunit;

namespace AutoSerialization.Tests;

public class ExpressionSecurityAndIsolationTests
{
    [Theory]
    [InlineData("System.IO.File.ReadAllText(\"secret.txt\")")]
    [InlineData("System.Diagnostics.Process.Start(\"cmd.exe\")")]
    [InlineData("System.Environment.GetEnvironmentVariable(\"SECRET\")")]
    [InlineData("typeof(System.String).Assembly.GetTypes()")]
    [InlineData("new System.Net.Http.HttpClient()")]
    [InlineData("AppDomain.CurrentDomain.GetAssemblies()")]
    [InlineData("Assembly.Load(\"EvilPlugin\")")]
    [InlineData("Activator.CreateInstance(typeof(object))")]
    [InlineData("eval(\"1 + 1\")")]
    public void ParseAndEvaluate_ArbitraryCSharpAndReflectionConstructs_AreDeterministicallyRejected(string maliciousInput)
    {
        var parseResult = ExpressionParser.Parse(maliciousInput);
        Assert.False(parseResult.IsValid);
        Assert.Null(parseResult.Expression);
        Assert.Contains(parseResult.Diagnostics, d => d.Code == ExpressionDiagnosticCodes.UnexpectedExpressionToken);

        var evalResult = ExpressionEvaluator.Evaluate(maliciousInput);
        Assert.False(evalResult.IsSuccess);
        Assert.Equal(ExpressionEvaluationFailureKind.SyntaxError, evalResult.FailureKind);
    }

    [Theory]
    [InlineData("""{"kind": "literal", "type": "System.Int32, System.Private.CoreLib, Version=10.0.0.0", "value": 42}""")]
    [InlineData("""{"kind": "variable", "variableName": "System.String, mscorlib"}""")]
    [InlineData("""{"kind": "nodeOutput", "nodeId": "System.IO.File, System.Runtime", "outputName": "out"}""")]
    public void Deserialize_ClrAssemblyQualifiedNamesInSerializedExpression_AreRejected(string maliciousJson)
    {
        bool ok = ExpressionSerializer.TryDeserialize(maliciousJson, out var expr, out var diagnostics);
        Assert.False(ok);
        Assert.Null(expr);
        Assert.NotEmpty(diagnostics);
    }

    [Fact]
    public void ExpressionImplementation_DoesNotReferenceRoslynDynamicCodeOrUiFrameworks()
    {
        var assembly = typeof(ExpressionNode).Assembly;
        var referencedNames = assembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(referencedNames, n => n.Contains("CodeAnalysis", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("CSharp", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("Maui", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("Blazor", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("MudBlazor", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedNames, n => n.Contains("Cytoscape", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ExpressionEvaluator_DoesNotPerformArbitraryClrReflectionOnPlainObjects()
    {
        // Placing an arbitrary CLR object (not ExpressionStructuredValue or Dictionary) in context
        // and attempting to access a CLR property on it must fail deterministically without invoking PropertyInfo.GetValue.
        var context = new ExpressionEvaluationContext()
            .SetVariable("PlainClrObject", new PlainClrTarget { SecretProperty = "TOP_SECRET_VALUE" });

        var result = ExpressionEvaluator.Evaluate("PlainClrObject.SecretProperty", context);
        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
    }

    private sealed class PlainClrTarget
    {
        public string SecretProperty { get; set; } = string.Empty;
    }
}

