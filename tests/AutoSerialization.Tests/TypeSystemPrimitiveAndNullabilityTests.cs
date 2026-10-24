using AutoCore;
using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemPrimitiveAndNullabilityTests
{
    [Theory]
    [InlineData("string", "string", AutomationTypeKind.Primitive, false)]
    [InlineData("STRING", "string", AutomationTypeKind.Primitive, false)]
    [InlineData("int", "int", AutomationTypeKind.Primitive, false)]
    [InlineData("long", "long", AutomationTypeKind.Primitive, false)]
    [InlineData("double", "double", AutomationTypeKind.Primitive, false)]
    [InlineData("bool", "bool", AutomationTypeKind.Primitive, false)]
    [InlineData("datetime", "datetime", AutomationTypeKind.Primitive, false)]
    [InlineData("bytes", "bytes", AutomationTypeKind.Primitive, false)]
    [InlineData("object", "object", AutomationTypeKind.Primitive, false)]
    [InlineData("void", "void", AutomationTypeKind.Void, false)]
    [InlineData("null", "null", AutomationTypeKind.Null, true)]
    public void Parse_PrimitiveAndBuiltInTypes_ReturnsExpectedDescriptor(
        string input,
        string expectedTypeId,
        AutomationTypeKind expectedKind,
        bool expectedNullable)
    {
        var descriptor = AutomationTypeDescriptor.Parse(input);

        Assert.Equal(expectedTypeId, descriptor.TypeId);
        Assert.Equal(expectedKind, descriptor.Kind);
        Assert.Equal(expectedNullable, descriptor.IsNullable);
        Assert.Equal(expectedTypeId, descriptor.ToCanonicalString());
    }

    [Fact]
    public void BuiltInSingletons_MatchExpectedProperties()
    {
        Assert.Equal("string", AutomationTypeDescriptor.String.TypeId);
        Assert.False(AutomationTypeDescriptor.String.IsNullable);
        Assert.True(AutomationTypeDescriptor.NullableString.IsNullable);
        Assert.Equal("string?", AutomationTypeDescriptor.NullableString.ToCanonicalString());

        Assert.Equal("int", AutomationTypeDescriptor.Integer.TypeId);
        Assert.False(AutomationTypeDescriptor.Integer.IsNullable);
        Assert.True(AutomationTypeDescriptor.NullableInteger.IsNullable);
        Assert.Equal("int?", AutomationTypeDescriptor.NullableInteger.ToCanonicalString());

        Assert.Equal("long", AutomationTypeDescriptor.Long.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableLong.IsNullable);

        Assert.Equal("double", AutomationTypeDescriptor.Double.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableDouble.IsNullable);

        Assert.Equal("bool", AutomationTypeDescriptor.Boolean.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableBoolean.IsNullable);

        Assert.Equal("datetime", AutomationTypeDescriptor.DateTime.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableDateTime.IsNullable);

        Assert.Equal("bytes", AutomationTypeDescriptor.Binary.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableBinary.IsNullable);

        Assert.Equal("object", AutomationTypeDescriptor.Object.TypeId);
        Assert.True(AutomationTypeDescriptor.NullableObject.IsNullable);

        Assert.Equal(AutomationTypeKind.Void, AutomationTypeDescriptor.Void.Kind);
        Assert.False(AutomationTypeDescriptor.Void.IsNullable);

        Assert.Equal(AutomationTypeKind.Null, AutomationTypeDescriptor.Null.Kind);
        Assert.True(AutomationTypeDescriptor.Null.IsNullable);
    }

    [Theory]
    [InlineData("int", true, false)]
    [InlineData("long", true, false)]
    [InlineData("double", true, false)]
    [InlineData("bool", true, false)]
    [InlineData("datetime", true, false)]
    [InlineData("string", false, true)]
    [InlineData("bytes", false, true)]
    [InlineData("object", false, true)]
    public void ValueVsReferenceSemanticPrimitives_AreClassifiedDeterministically(
        string typeId,
        bool expectedValueSemantic,
        bool expectedReferenceSemantic)
    {
        var descriptor = AutomationTypeDescriptor.Parse(typeId);

        Assert.Equal(expectedValueSemantic, descriptor.IsValueSemantic);
        Assert.Equal(expectedReferenceSemantic, descriptor.IsReferenceSemantic);
        Assert.Equal(expectedValueSemantic, AutomationTypeIdentifiers.ValueSemanticPrimitives.Contains(typeId));
        Assert.Equal(expectedReferenceSemantic, AutomationTypeIdentifiers.ReferenceSemanticPrimitives.Contains(typeId));
    }

    [Fact]
    public void WithNullability_AndHelpers_PreserveTypeIdentity()
    {
        var nonNull = AutomationTypeDescriptor.String;
        var nullable = nonNull.WithNullability(true);

        Assert.True(nullable.IsNullable);
        Assert.Equal("string?", nullable.ToCanonicalString());
        Assert.Equal(nonNull, nullable.WithNullability(false));

        // Void cannot be nullable
        Assert.Throws<InvalidOperationException>(() => AutomationTypeDescriptor.Void.WithNullability(true));

        // Null is always nullable
        Assert.Same(AutomationTypeDescriptor.Null, AutomationTypeDescriptor.Null.WithNullability(false));
    }

    [Fact]
    public void CaseInsensitiveEquality_AndHashCode_AreDeterministic()
    {
        var lower = AutomationTypeDescriptor.Parse("service/Acme.Plugin/CustomerRecord@1.0?");
        var upper = AutomationTypeDescriptor.Parse("SERVICE/ACME.PLUGIN/CUSTOMERRECORD@1.0?");

        Assert.Equal(lower, upper);
        Assert.Equal(lower.GetHashCode(), upper.GetHashCode());

        var str1 = AutomationTypeDescriptor.Parse("STRING?");
        var str2 = AutomationTypeDescriptor.NullableString;
        Assert.Equal(str1, str2);
        Assert.Equal(str1.GetHashCode(), str2.GetHashCode());
    }

    [Theory]
    [InlineData("string", "string", true, TypeConversionKind.Identity, null)]
    [InlineData("string", "string?", true, TypeConversionKind.Implicit, null)]
    [InlineData("string?", "string", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("int", "int?", true, TypeConversionKind.Implicit, null)]
    [InlineData("int?", "int", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("null", "string?", true, TypeConversionKind.Implicit, null)]
    [InlineData("null", "string", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("null", "int?", true, TypeConversionKind.Implicit, null)]
    [InlineData("null", "int", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("null", "null", true, TypeConversionKind.Identity, null)]
    [InlineData("string?", "null", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleType)]
    public void NullabilityCompatibility_MatchesMandatorySpecification(
        string sourceExpr,
        string targetExpr,
        bool expectedAssignable,
        TypeConversionKind expectedConversion,
        string? expectedDiagnosticCode)
    {
        var source = AutomationTypeDescriptor.Parse(sourceExpr);
        var target = AutomationTypeDescriptor.Parse(targetExpr);

        var eval = AutomationTypeCompatibility.Evaluate(source, target);

        Assert.Equal(expectedAssignable, eval.IsAssignable);
        Assert.Equal(expectedAssignable, AutomationTypeCompatibility.IsAssignable(source, target));
        Assert.Equal(expectedConversion, eval.ConversionKind);
        Assert.Equal(expectedConversion, AutomationTypeCompatibility.ClassifyConversion(source, target));
        Assert.Equal(expectedDiagnosticCode, eval.DiagnosticCode);
    }

    [Fact]
    public void NullValueType_IsDistinctFromNullableValueType()
    {
        var nullLiteralType = AutomationTypeDescriptor.Null;
        var nullableStringType = AutomationTypeDescriptor.NullableString;
        var nonNullStringType = AutomationTypeDescriptor.String;

        Assert.NotEqual(nullLiteralType, nullableStringType);
        Assert.Equal(AutomationTypeKind.Null, nullLiteralType.Kind);
        Assert.Equal(AutomationTypeKind.Primitive, nullableStringType.Kind);

        // null -> string? is allowed; null -> string is rejected
        Assert.True(AutomationTypeCompatibility.IsAssignable(nullLiteralType, nullableStringType));
        Assert.False(AutomationTypeCompatibility.IsAssignable(nullLiteralType, nonNullStringType));

        // string? -> null is rejected because a typed variable cannot be assigned to the 'null' singleton type
        Assert.False(AutomationTypeCompatibility.IsAssignable(nullableStringType, nullLiteralType));
    }

    [Theory]
    [InlineData("MyPlugin.Customer, MyPlugin, Version=1.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089")]
    [InlineData("System.String, mscorlib, Version=4.0.0.0")]
    [InlineData("System.Collections.Generic.List`1[[System.String, System.Private.CoreLib]]")]
    [InlineData("Acme.Type, AssemblyName")]
    public void ClrAssemblyQualifiedNames_AreRejectedAsCanonicalTypeIdentity(string clrTypeString)
    {
        Assert.True(AutomationTypeIdentifiers.IsClrAssemblyQualified(clrTypeString));
        Assert.False(AutomationTypeDescriptor.TryParse(clrTypeString, out _));
        Assert.Throws<FormatException>(() => AutomationTypeDescriptor.Parse(clrTypeString));

        var parsed = AutomationTypeDescriptor.ParseOrUnknown(clrTypeString);
        Assert.Equal(AutomationTypeKind.Unknown, parsed.Kind);

        var registry = new AutomationTypeRegistry();
        var validation = registry.ValidateTypeDescriptor(parsed);

        Assert.False(validation.IsValid);
        Assert.Contains(validation.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeIdentifier);
    }

    [Fact]
    public void UnknownTypes_AndMalformedIdentifiers_ProduceDeterministicDiagnostics()
    {
        var registry = new AutomationTypeRegistry();

        // Missing descriptor
        var missingResult = registry.ValidateTypeDescriptor(null);
        Assert.False(missingResult.IsValid);
        Assert.Contains(missingResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.MissingTypeIdentifier);

        // Unrecognized primitive name
        var unknownPrimitive = AutomationTypeDescriptor.Parse("decimal128");
        Assert.Equal(AutomationTypeKind.Unknown, unknownPrimitive.Kind);
        var unknownResult = registry.ValidateTypeDescriptor(unknownPrimitive);
        Assert.False(unknownResult.IsValid);
        Assert.Contains(unknownResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnknownType);

        // Malformed service type (missing type segment)
        var malformedService = AutomationTypeDescriptor.ParseOrUnknown("service/onlyOneSegment");
        Assert.Equal(AutomationTypeKind.Unknown, malformedService.Kind);
        var malformedResult = registry.ValidateTypeDescriptor(malformedService);
        Assert.False(malformedResult.IsValid);
        Assert.Contains(malformedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeIdentifier);

        // Void marked nullable manually
        var invalidVoid = new AutomationTypeDescriptor
        {
            Kind = AutomationTypeKind.Void,
            TypeId = "void",
            IsNullable = true
        };
        var invalidVoidResult = registry.ValidateTypeDescriptor(invalidVoid);
        Assert.False(invalidVoidResult.IsValid);
        Assert.Contains(invalidVoidResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeMetadata);
    }
}
