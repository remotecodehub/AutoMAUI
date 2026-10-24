using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemCompatibilityAndConversionsTests
{
    [Theory]
    // Numeric conversions
    [InlineData("int", "long", true, TypeConversionKind.Implicit, null)]
    [InlineData("int", "double", true, TypeConversionKind.Implicit, null)]
    [InlineData("long", "double", true, TypeConversionKind.Implicit, null)]
    [InlineData("int", "long?", true, TypeConversionKind.Implicit, null)]
    [InlineData("int?", "long?", true, TypeConversionKind.Implicit, null)]
    [InlineData("int?", "long", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("long", "int", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("double", "int", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("double", "long", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    // String conversions
    [InlineData("string", "int", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("string", "long", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("string", "double", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("string", "bool", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("string", "datetime", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("int", "string", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("bool", "string", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("datetime", "string", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    // Object upcasts and downcasts
    [InlineData("string", "object", true, TypeConversionKind.Implicit, null)]
    [InlineData("string?", "object?", true, TypeConversionKind.Implicit, null)]
    [InlineData("string?", "object", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("int", "object", true, TypeConversionKind.Implicit, null)]
    [InlineData("int?", "object?", true, TypeConversionKind.Implicit, null)]
    [InlineData("int?", "object", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("object", "string", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("object", "int", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("object", "service/Acme/Order", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleType)]
    // Unsupported primitive conversions
    [InlineData("int", "bool", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("bool", "int", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("bytes", "int", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleType)]
    [InlineData("datetime", "int", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleType)]
    // Void rules
    [InlineData("void", "void", true, TypeConversionKind.Identity, null)]
    [InlineData("void", "string", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.InvalidPortTypeBinding)]
    [InlineData("string", "void", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.InvalidPortTypeBinding)]
    // Structured type compatibility
    [InlineData("service/Acme/Order", "service/Acme/Order", true, TypeConversionKind.Identity, null)]
    [InlineData("service/Acme/Order", "service/Acme/Order?", true, TypeConversionKind.Implicit, null)]
    [InlineData("service/Acme/Order?", "service/Acme/Order", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("service/Acme/Order@1.2", "service/Acme/Order@1.0", true, TypeConversionKind.Implicit, null)]
    [InlineData("service/Acme/Order@1.0", "service/Acme/Order@1.2", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.UnsupportedTypeVersion)]
    [InlineData("service/Acme/Order@2.0", "service/Acme/Order@1.0", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.UnsupportedTypeVersion)]
    [InlineData("service/Acme/Order", "service/Acme/Invoice", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleCustomType)]
    [InlineData("service/Acme/Order", "object", true, TypeConversionKind.Implicit, null)]
    public void Evaluate_AllConversionAndAssignabilityCases_AreDeterministic(
        string sourceExpr,
        string targetExpr,
        bool expectedAssignable,
        TypeConversionKind expectedConversion,
        string? expectedDiagnosticCode)
    {
        var source = AutomationTypeDescriptor.Parse(sourceExpr);
        var target = AutomationTypeDescriptor.Parse(targetExpr);

        var result = AutomationTypeCompatibility.Evaluate(source, target);

        Assert.Equal(expectedAssignable, result.IsAssignable);
        Assert.Equal(expectedAssignable, AutomationTypeCompatibility.IsAssignable(source, target));
        Assert.Equal(expectedConversion, result.ConversionKind);
        Assert.Equal(expectedConversion, AutomationTypeCompatibility.ClassifyConversion(source, target));
        Assert.Equal(expectedDiagnosticCode, result.DiagnosticCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Evaluate_UnknownTypes_ProduceUnknownTypeDiagnostic()
    {
        var unknown = AutomationTypeDescriptor.Unknown("unrecognized_type");
        var evalSourceUnknown = AutomationTypeCompatibility.Evaluate(unknown, AutomationTypeDescriptor.String);
        Assert.False(evalSourceUnknown.IsAssignable);
        Assert.Equal(TypeConversionKind.Unsupported, evalSourceUnknown.ConversionKind);
        Assert.Equal(TypeDiagnosticCodes.UnknownType, evalSourceUnknown.DiagnosticCode);

        var evalTargetUnknown = AutomationTypeCompatibility.Evaluate(AutomationTypeDescriptor.String, unknown);
        Assert.False(evalTargetUnknown.IsAssignable);
        Assert.Equal(TypeDiagnosticCodes.UnknownType, evalTargetUnknown.DiagnosticCode);
    }
}
