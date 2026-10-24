using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemCollectionsAndStructuredTests
{
    [Theory]
    [InlineData("string[]", "string", false, false, "string[]")]
    [InlineData("int[]", "int", false, false, "int[]")]
    [InlineData("object[]", "object", false, false, "object[]")]
    [InlineData("string[]?", "string", false, true, "string[]?")]
    [InlineData("string?[]", "string", true, false, "string?[]")]
    [InlineData("string?[]?", "string", true, true, "string?[]?")]
    [InlineData("collection<string>", "string", false, false, "string[]")]
    [InlineData("collection<int?>?", "int", true, true, "int?[]?")]
    public void Parse_Collections_HandlesArrayAndGenericSyntax(
        string expression,
        string expectedElementTypeId,
        bool expectedElementNullable,
        bool expectedCollectionNullable,
        string expectedCanonical)
    {
        var descriptor = AutomationTypeDescriptor.Parse(expression);

        Assert.Equal(AutomationTypeKind.Collection, descriptor.Kind);
        Assert.Equal(AutomationTypeIdentifiers.Collection, descriptor.TypeId);
        Assert.Equal(expectedCollectionNullable, descriptor.IsNullable);
        Assert.NotNull(descriptor.ElementType);
        Assert.Equal(expectedElementTypeId, descriptor.ElementType!.TypeId);
        Assert.Equal(expectedElementNullable, descriptor.ElementType.IsNullable);
        Assert.Equal(expectedCanonical, descriptor.ToCanonicalString());
    }

    [Fact]
    public void CollectionOf_NestedAndStructuredCollections_AreSupported()
    {
        var nested = AutomationTypeDescriptor.Parse("string[][]");
        Assert.Equal(AutomationTypeKind.Collection, nested.Kind);
        Assert.NotNull(nested.ElementType);
        Assert.Equal(AutomationTypeKind.Collection, nested.ElementType!.Kind);
        Assert.Equal("string", nested.ElementType.ElementType!.TypeId);
        Assert.Equal("string[][]", nested.ToCanonicalString());

        var customElement = AutomationTypeDescriptor.Structured("Acme.Http", "Header", isNullable: false, schemaVersion: "1.0");
        var customArray = AutomationTypeDescriptor.CollectionOf(customElement, isNullable: true);
        Assert.Equal("service/Acme.Http/Header@1.0[]?", customArray.ToCanonicalString());

        // Void and Null cannot be collection elements
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Void));
        Assert.Throws<ArgumentException>(() => AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Null));
    }

    [Theory]
    [InlineData("string[]", "object[]", true, TypeConversionKind.Implicit, null)]
    [InlineData("string[]", "string[]", true, TypeConversionKind.Identity, null)]
    [InlineData("string[]", "int[]", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleCollectionType)]
    [InlineData("string[]?", "string[]", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleNullability)]
    [InlineData("string[]", "string[]?", true, TypeConversionKind.Implicit, null)]
    [InlineData("string[]", "string?[]", true, TypeConversionKind.Implicit, null)]
    [InlineData("string?[]", "string[]", false, TypeConversionKind.Explicit, TypeDiagnosticCodes.IncompatibleCollectionType)]
    [InlineData("int[]", "object[]", false, TypeConversionKind.Unsupported, TypeDiagnosticCodes.IncompatibleCollectionType)]
    [InlineData("service/Acme/Order[]", "object[]", true, TypeConversionKind.Implicit, null)]
    [InlineData("string[]", "object", true, TypeConversionKind.Implicit, null)]
    public void CollectionCompatibility_MatchesMandatorySpecification(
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
        Assert.Equal(expectedConversion, result.ConversionKind);
        Assert.Equal(expectedDiagnosticCode, result.DiagnosticCode);
    }

    [Fact]
    public void StructuredTypeDescriptor_ValidatesAndConvertsToTypeDescriptor()
    {
        var structured = new StructuredTypeDescriptor
        {
            TypeId = "service/Acme.Crm/Contact",
            ServiceId = "Acme.Crm",
            TypeName = "Contact",
            SchemaVersion = "1.2",
            Description = "CRM contact record",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "id",
                    Type = AutomationTypeDescriptor.String,
                    IsRequired = true
                },
                new StructuredTypePropertyDescriptor
                {
                    Name = "age",
                    Type = AutomationTypeDescriptor.NullableInteger,
                    IsRequired = false
                },
                new StructuredTypePropertyDescriptor
                {
                    Name = "tags",
                    Type = AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.String),
                    IsRequired = true
                }
            ],
            Metadata = new Dictionary<string, string> { ["category"] = "crm" }
        };

        var registry = new AutomationTypeRegistry();
        var validation = registry.ValidateStructuredTypeDescriptor(structured);
        Assert.True(validation.IsValid);

        var typeRef = structured.ToTypeDescriptor(isNullable: true);
        Assert.Equal(AutomationTypeKind.Structured, typeRef.Kind);
        Assert.Equal("service/Acme.Crm/Contact", typeRef.TypeId);
        Assert.Equal("Acme.Crm", typeRef.ServiceId);
        Assert.Equal("Contact", typeRef.TypeName);
        Assert.Equal("1.2", typeRef.SchemaVersion);
        Assert.True(typeRef.IsNullable);
        Assert.Equal("service/Acme.Crm/Contact@1.2?", typeRef.ToCanonicalString());

        // Test parameterized constructors of StructuredTypePropertyDescriptor and StructuredTypeDescriptor
        var propCtor = new StructuredTypePropertyDescriptor(
            "email",
            AutomationTypeDescriptor.String,
            isRequired: true,
            displayName: "Email Address",
            description: "Primary email",
            defaultValue: "user@example.com");
        Assert.Equal("email", propCtor.Name);
        Assert.Equal(AutomationTypeDescriptor.String, propCtor.Type);
        Assert.True(propCtor.IsRequired);
        Assert.Equal("Email Address", propCtor.DisplayName);
        Assert.Equal("Primary email", propCtor.Description);
        Assert.Equal("user@example.com", propCtor.DefaultValue);

        var descCtor = new StructuredTypeDescriptor(
            "Acme.Crm",
            "Account",
            schemaVersion: "1.0",
            properties: [propCtor],
            displayName: "CRM Account",
            description: "Account entity",
            metadata: new Dictionary<string, string> { ["tier"] = "enterprise" });
        Assert.Equal("service/Acme.Crm/Account", descCtor.TypeId);
        Assert.Equal("Acme.Crm", descCtor.ServiceId);
        Assert.Equal("Account", descCtor.TypeName);
        Assert.Equal("1.0", descCtor.SchemaVersion);
        Assert.Single(descCtor.Properties);
        Assert.Equal("CRM Account", descCtor.DisplayName);
        Assert.Equal("Account entity", descCtor.Description);
        Assert.Equal("enterprise", descCtor.Metadata!["tier"]);

        var invalidCtor = new StructuredTypeDescriptor("invalid service!", "bad type!");
        Assert.Equal("service/invalid service!/bad type!", invalidCtor.TypeId);
    }

    [Fact]
    public void ValidateStructuredTypeDescriptor_DetectsInvalidDefinitions()
    {
        var registry = new AutomationTypeRegistry();

        Assert.False(registry.ValidateStructuredTypeDescriptor(null).IsValid);

        // Missing serviceId / typeName
        var missingNames = new StructuredTypeDescriptor { TypeId = "", ServiceId = "", TypeName = "" };
        var r1 = registry.ValidateStructuredTypeDescriptor(missingNames);
        Assert.Contains(r1.Diagnostics, d => d.Code == TypeDiagnosticCodes.MissingTypeIdentifier);

        // CLR assembly-qualified name
        var clrType = new StructuredTypeDescriptor
        {
            TypeId = "MyPlugin.Dto, MyPlugin, Version=1.0.0.0",
            ServiceId = "MyPlugin",
            TypeName = "Dto, Version=1.0.0.0"
        };
        var r2 = registry.ValidateStructuredTypeDescriptor(clrType);
        Assert.Contains(r2.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeIdentifier);

        // Mismatched typeId and duplicate/void properties
        var badProps = new StructuredTypeDescriptor
        {
            TypeId = "service/Acme/WrongName",
            ServiceId = "Acme",
            TypeName = "RightName",
            SchemaVersion = "invalid-ver",
            Properties =
            [
                new StructuredTypePropertyDescriptor { Name = "prop1", Type = AutomationTypeDescriptor.String },
                new StructuredTypePropertyDescriptor { Name = "prop1", Type = AutomationTypeDescriptor.Integer },
                new StructuredTypePropertyDescriptor { Name = "voidProp", Type = AutomationTypeDescriptor.Void },
                new StructuredTypePropertyDescriptor { Name = "invalid name!", Type = AutomationTypeDescriptor.Boolean }
            ]
        };
        var r3 = registry.ValidateStructuredTypeDescriptor(badProps);
        Assert.False(r3.IsValid);
        Assert.Contains(r3.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeMetadata);
        Assert.Contains(r3.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnsupportedTypeVersion);
    }

    [Fact]
    public void TypeSchemaEvolutionEvaluator_EvaluatesAllEvolutionScenariosDeterministically()
    {
        var baseline = new StructuredTypeDescriptor
        {
            TypeId = "service/Acme.Orders/Invoice",
            ServiceId = "Acme.Orders",
            TypeName = "Invoice",
            SchemaVersion = "1.0",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "invoiceId",
                    Type = AutomationTypeDescriptor.String,
                    IsRequired = true
                },
                new StructuredTypePropertyDescriptor
                {
                    Name = "notes",
                    Type = AutomationTypeDescriptor.NullableString,
                    IsRequired = false
                }
            ]
        };

        // 1. Identical schema
        var identical = TypeSchemaEvolutionEvaluator.Evaluate(baseline, baseline);
        Assert.True(identical.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Identical, identical.Status);

        // 2. Compatible evolution: optional nullable property added in minor version 1.1
        var compatibleAdded = baseline with
        {
            SchemaVersion = "1.1",
            Properties =
            [
                .. baseline.Properties,
                new StructuredTypePropertyDescriptor
                {
                    Name = "discountCode",
                    Type = AutomationTypeDescriptor.NullableString,
                    IsRequired = false
                }
            ]
        };
        var compatResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, compatibleAdded);
        Assert.True(compatResult.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Compatible, compatResult.Status);
        Assert.Empty(compatResult.Diagnostics);

        // 3. Incompatible: required non-nullable property added
        var requiredAdded = baseline with
        {
            SchemaVersion = "1.1",
            Properties =
            [
                .. baseline.Properties,
                new StructuredTypePropertyDescriptor
                {
                    Name = "taxId",
                    Type = AutomationTypeDescriptor.String,
                    IsRequired = true
                }
            ]
        };
        var reqAddedResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, requiredAdded);
        Assert.False(reqAddedResult.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Incompatible, reqAddedResult.Status);
        Assert.Contains(reqAddedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypePropertyAddedRequired);

        // 4. Incompatible: property removed
        var propRemoved = baseline with
        {
            SchemaVersion = "1.1",
            Properties = [baseline.Properties[0]]
        };
        var removedResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, propRemoved);
        Assert.False(removedResult.IsCompatible);
        Assert.Contains(removedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypePropertyRemoved);

        // 5. Incompatible: property type changed (string -> int)
        var propTypeChanged = baseline with
        {
            SchemaVersion = "1.1",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "invoiceId",
                    Type = AutomationTypeDescriptor.Integer,
                    IsRequired = true
                },
                baseline.Properties[1]
            ]
        };
        var typeChangedResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, propTypeChanged);
        Assert.False(typeChangedResult.IsCompatible);
        Assert.Contains(typeChangedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypePropertyTypeChanged);

        // 6. Incompatible: property nullability changed (string -> string? on baseline non-null property)
        var propNullabilityChanged = baseline with
        {
            SchemaVersion = "1.1",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "invoiceId",
                    Type = AutomationTypeDescriptor.NullableString,
                    IsRequired = true
                },
                baseline.Properties[1]
            ]
        };
        var nullChangedResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, propNullabilityChanged);
        Assert.False(nullChangedResult.IsCompatible);
        Assert.Contains(nullChangedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypePropertyNullabilityChanged);

        // 7. Type removed (updated is null)
        var typeRemovedResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, null);
        Assert.False(typeRemovedResult.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Incompatible, typeRemovedResult.Status);
        Assert.Contains(typeRemovedResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypeRemoved);

        // 8. Unknown / malformed schema version
        var badVersion = baseline with { SchemaVersion = "invalid" };
        var badVersionResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, badVersion);
        Assert.False(badVersionResult.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Unknown, badVersionResult.Status);
        Assert.Contains(badVersionResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnsupportedTypeVersion);

        // 9. Major version bump (1.0 -> 2.0)
        var majorBump = baseline with { SchemaVersion = "2.0" };
        var majorBumpResult = TypeSchemaEvolutionEvaluator.Evaluate(baseline, majorBump);
        Assert.False(majorBumpResult.IsCompatible);
        Assert.Contains(majorBumpResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnsupportedTypeVersion);

        // 10. Null baseline, different TypeId, invalid baseline version, property widening, optional->required, required->optional
        Assert.Equal(TypeSchemaEvolutionStatus.Unknown, TypeSchemaEvolutionEvaluator.Evaluate(null, baseline).Status);

        var diffType = baseline with { TypeId = "service/Acme.Orders/Other" };
        Assert.Equal(TypeSchemaEvolutionStatus.Incompatible, TypeSchemaEvolutionEvaluator.Evaluate(baseline, diffType).Status);

        var badBaselineVer = baseline with { SchemaVersion = "bad" };
        Assert.Equal(TypeSchemaEvolutionStatus.Unknown, TypeSchemaEvolutionEvaluator.Evaluate(badBaselineVer, baseline).Status);

        var intBaseline = new StructuredTypeDescriptor("Acme.Math", "Counter", "1.0",
            [new StructuredTypePropertyDescriptor("count", AutomationTypeDescriptor.Integer, isRequired: true),
             new StructuredTypePropertyDescriptor("label", AutomationTypeDescriptor.NullableString, isRequired: false)]);
        var widenedCandidate = new StructuredTypeDescriptor("Acme.Math", "Counter", "1.1",
            [new StructuredTypePropertyDescriptor("count", AutomationTypeDescriptor.Long, isRequired: false),
             new StructuredTypePropertyDescriptor("label", AutomationTypeDescriptor.NullableString, isRequired: false)]);
        var widenedResult = TypeSchemaEvolutionEvaluator.Evaluate(intBaseline, widenedCandidate);
        Assert.True(widenedResult.IsCompatible);
        Assert.Equal(TypeSchemaEvolutionStatus.Compatible, widenedResult.Status);

        var optToReqCandidate = new StructuredTypeDescriptor("Acme.Math", "Counter", "1.1",
            [new StructuredTypePropertyDescriptor("count", AutomationTypeDescriptor.Integer, isRequired: true),
             new StructuredTypePropertyDescriptor("label", AutomationTypeDescriptor.NullableString, isRequired: true)]);
        var optToReqResult = TypeSchemaEvolutionEvaluator.Evaluate(intBaseline, optToReqCandidate);
        Assert.False(optToReqResult.IsCompatible);
        Assert.Contains(optToReqResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.TypePropertyAddedRequired);
    }

    [Fact]
    public void PublicTypeDescriptor_AndServiceMetadata_IntegrateCleanlyWithTypeSystem()
    {
        // Primitive PublicTypeDescriptor round-trip
        var pubString = new PublicTypeDescriptor(PublicTypeIdentifiers.String, isNullable: true);
        var autoString = AutomationTypeDescriptor.FromPublicTypeDescriptor(pubString);
        Assert.Equal(AutomationTypeDescriptor.NullableString, autoString);
        Assert.Equal(pubString, autoString.ToPublicTypeDescriptor());

        // Collection PublicTypeDescriptor round-trip
        var pubIntArray = new PublicTypeDescriptor(PublicTypeIdentifiers.Object, isNullable: false, elementTypeIdentifier: PublicTypeIdentifiers.Integer);
        var autoIntArray = AutomationTypeDescriptor.FromPublicTypeDescriptor(pubIntArray);
        Assert.Equal("int[]", autoIntArray.ToCanonicalString());
        Assert.Equal(pubIntArray, autoIntArray.ToPublicTypeDescriptor());

        // ServiceDescriptor registration and resolution
        var service = new ServiceDescriptor(
            Id: "Acme.Pdf",
            DisplayName: "PDF Service",
            Description: "PDF manipulation",
            Version: "1.0.0",
            Capabilities: [new CapabilityDescriptor("core", "Core")],
            Properties:
            [
                new PropertyDescriptor("defaultAuthor", new PublicTypeDescriptor("string", isNullable: true), "Default Author")
            ],
            Actions:
            [
                new ActionDescriptor(
                    Id: "extractPages",
                    DisplayName: "Extract Pages",
                    Description: null,
                    Parameters:
                    [
                        new ParameterDescriptor("sourcePath", new PublicTypeDescriptor("string"), "Source Path"),
                        new ParameterDescriptor("pageNumbers", new PublicTypeDescriptor("int[]", isNullable: false, elementTypeIdentifier: "int"), "Pages")
                    ],
                    Output: new OutputDescriptor("extractedBytes", new PublicTypeDescriptor("bytes"), "Bytes"))
            ]);

        var registry = new AutomationTypeRegistry();
        registry.RegisterService(service);

        Assert.True(registry.TryResolveServicePropertyType("Acme.Pdf", "defaultAuthor", out var propType, out _));
        Assert.Equal(AutomationTypeDescriptor.NullableString, propType);

        Assert.True(registry.TryResolveActionInputType("Acme.Pdf", "extractPages", "sourcePath", out var p1Type, out _));
        Assert.Equal(AutomationTypeDescriptor.String, p1Type);

        Assert.True(registry.TryResolveActionInputType("Acme.Pdf", "extractPages", "pageNumbers", out var p2Type, out _));
        Assert.Equal("int[]", p2Type!.ToCanonicalString());

        Assert.True(registry.TryResolveActionOutputType("Acme.Pdf", "extractPages", "output", out var outType, out _));
        Assert.Equal(AutomationTypeDescriptor.Binary, outType);

        // Additional registry lookup, variable registration, and error branches
        registry.RegisterVariable("batchLimit", AutomationTypeDescriptor.Integer);
        Assert.True(registry.TryGetVariableType("batchLimit", out var varType));
        Assert.Equal(AutomationTypeDescriptor.Integer, varType);
        Assert.Single(registry.VariableTypes);
        Assert.Single(registry.Services);

        var customSchema = new StructuredTypeDescriptor("Acme.Pdf", "PageMetadata", "1.0",
            [new StructuredTypePropertyDescriptor("pageNumber", AutomationTypeDescriptor.Integer)]);
        registry.RegisterStructuredType(customSchema);
        Assert.True(registry.TryGetStructuredType("service/Acme.Pdf/PageMetadata", out var foundSchema));
        Assert.Equal(customSchema, foundSchema);
        Assert.Single(registry.StructuredTypes);

        // ValidateTypeDescriptor edge branches (inconsistent serviceId/typeName, invalid schemaVersion, version mismatch, collection without element)
        var inconsistentStruct = new AutomationTypeDescriptor
        {
            TypeId = "service/Acme.Pdf/PageMetadata",
            Kind = AutomationTypeKind.Structured,
            ServiceId = "WrongService",
            TypeName = "WrongName",
            SchemaVersion = "2.0"
        };
        var incResult = registry.ValidateTypeDescriptor(inconsistentStruct, requireRegisteredCustomTypes: true);
        Assert.False(incResult.IsValid);
        Assert.Contains(incResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.InvalidTypeMetadata);
        Assert.Contains(incResult.Diagnostics, d => d.Code == TypeDiagnosticCodes.UnsupportedTypeVersion);

        var badSchemaVerDesc = new AutomationTypeDescriptor
        {
            TypeId = "service/Acme.Pdf/PageMetadata",
            Kind = AutomationTypeKind.Structured,
            SchemaVersion = "not-a-version"
        };
        Assert.False(registry.ValidateTypeDescriptor(badSchemaVerDesc).IsValid);

        var collectionMissingElem = new AutomationTypeDescriptor
        {
            TypeId = "collection",
            Kind = AutomationTypeKind.Collection,
            ElementType = null
        };
        Assert.False(registry.ValidateTypeDescriptor(collectionMissingElem).IsValid);

        var collectionVoidElem = new AutomationTypeDescriptor
        {
            TypeId = "collection",
            Kind = AutomationTypeKind.Collection,
            ElementType = AutomationTypeDescriptor.Void
        };
        Assert.False(registry.ValidateTypeDescriptor(collectionVoidElem).IsValid);

        var invalidNullDesc = new AutomationTypeDescriptor
        {
            TypeId = "null",
            Kind = AutomationTypeKind.Null,
            IsNullable = false
        };
        Assert.False(registry.ValidateTypeDescriptor(invalidNullDesc).IsValid);

        var primitiveWithElem = new AutomationTypeDescriptor
        {
            TypeId = "string",
            Kind = AutomationTypeKind.Primitive,
            ElementType = AutomationTypeDescriptor.Integer
        };
        Assert.False(registry.ValidateTypeDescriptor(primitiveWithElem).IsValid);

        // Action/Property resolution failure diagnostics
        Assert.False(registry.TryResolveServicePropertyType("UnknownSvc", "prop", out _, out var d1));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d1!.Code);

        Assert.False(registry.TryResolveServicePropertyType("Acme.Pdf", "unknownProp", out _, out var d2));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d2!.Code);

        Assert.False(registry.TryResolveActionInputType("UnknownSvc", "act", "p", out _, out var d3));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d3!.Code);

        Assert.False(registry.TryResolveActionInputType("Acme.Pdf", "unknownAct", "p", out _, out var d4));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d4!.Code);

        Assert.False(registry.TryResolveActionInputType("Acme.Pdf", "extractPages", "unknownParam", out _, out var d5));
        Assert.Equal(TypeDiagnosticCodes.InvalidPortTypeBinding, d5!.Code);

        Assert.False(registry.TryResolveActionOutputType("UnknownSvc", "act", "output", out _, out var d6));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d6!.Code);

        Assert.False(registry.TryResolveActionOutputType("Acme.Pdf", "unknownAct", "output", out _, out var d7));
        Assert.Equal(TypeDiagnosticCodes.MissingTypeMetadata, d7!.Code);

        Assert.False(registry.TryResolveActionOutputType("Acme.Pdf", "extractPages", "wrongPortName", out _, out var d8));
        Assert.Equal(TypeDiagnosticCodes.InvalidPortTypeBinding, d8!.Code);
    }
}
