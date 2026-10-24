using System.Text.Json;
using Xunit;

namespace AutoSerialization.Tests;

public class TypeSystemSerializationTests
{
    [Theory]
    [InlineData("string")]
    [InlineData("string?")]
    [InlineData("int")]
    [InlineData("int?")]
    [InlineData("long")]
    [InlineData("double")]
    [InlineData("bool")]
    [InlineData("datetime")]
    [InlineData("bytes")]
    [InlineData("object")]
    [InlineData("void")]
    [InlineData("null")]
    [InlineData("string[]")]
    [InlineData("int[]?")]
    [InlineData("string?[]?")]
    [InlineData("service/Acme.Orders/Invoice@1.0")]
    [InlineData("service/Acme.Orders/Invoice@1.2?")]
    [InlineData("service/Acme.Orders/Invoice@1.0[]")]
    public void CompactAndExpandedJson_RoundTripDeterministically(string typeExpr)
    {
        var original = AutomationTypeDescriptor.Parse(typeExpr);

        // Compact JSON round-trip
        string compactJson = AutomationTypeSerializer.SerializeCompact(original);
        var fromCompact = AutomationTypeSerializer.Deserialize(compactJson);
        Assert.Equal(original, fromCompact);
        Assert.Equal(compactJson, AutomationTypeSerializer.SerializeCompact(fromCompact));

        // Expanded JSON round-trip
        string expandedJson = AutomationTypeSerializer.Serialize(original);
        var fromExpanded = AutomationTypeSerializer.Deserialize(expandedJson);
        Assert.Equal(original, fromExpanded);
        Assert.Equal(expandedJson, AutomationTypeSerializer.Serialize(fromExpanded));
    }

    [Fact]
    public void TypeDescriptorJsonObject_PreservesServiceIdAndSchemaVersion()
    {
        var descriptor = AutomationTypeDescriptor.Structured("Acme.Analytics", "Metric", isNullable: false, schemaVersion: "1.0");

        string json = AutomationTypeSerializer.Serialize(descriptor);
        Assert.StartsWith("{", json);

        var restored = AutomationTypeSerializer.Deserialize(json);
        Assert.Equal(descriptor, restored);
        Assert.Equal("Acme.Analytics", restored.ServiceId);
        Assert.Equal("Metric", restored.TypeName);
        Assert.Equal("1.0", restored.SchemaVersion);
    }

    [Fact]
    public void StructuredTypeDescriptor_RoundTripsDeterministically()
    {
        var structured = new StructuredTypeDescriptor
        {
            TypeId = "service/Acme.Shipping/Shipment",
            ServiceId = "Acme.Shipping",
            TypeName = "Shipment",
            SchemaVersion = "1.0",
            Description = "Represents a shipping manifest",
            Properties =
            [
                new StructuredTypePropertyDescriptor
                {
                    Name = "trackingNumber",
                    Type = AutomationTypeDescriptor.String,
                    IsRequired = true,
                    Description = "Carrier tracking ID"
                },
                new StructuredTypePropertyDescriptor
                {
                    Name = "items",
                    Type = AutomationTypeDescriptor.Parse("service/Acme.Shipping/LineItem@1.0[]"),
                    IsRequired = true
                },
                new StructuredTypePropertyDescriptor
                {
                    Name = "deliveredAt",
                    Type = AutomationTypeDescriptor.NullableDateTime,
                    IsRequired = false
                }
            ],
            Metadata = new Dictionary<string, string> { ["domain"] = "logistics" }
        };

        string json1 = AutomationTypeSerializer.SerializeStructured(structured);
        var deserialized = AutomationTypeSerializer.DeserializeStructured(json1);
        string json2 = AutomationTypeSerializer.SerializeStructured(deserialized);

        Assert.Equal(json1, json2);
        Assert.Equal(structured.TypeId, deserialized.TypeId);
        Assert.Equal(structured.ServiceId, deserialized.ServiceId);
        Assert.Equal(structured.TypeName, deserialized.TypeName);
        Assert.Equal(3, deserialized.Properties.Count);
        Assert.Equal(AutomationTypeDescriptor.String, deserialized.Properties[0].Type);
        Assert.Equal(AutomationTypeDescriptor.Parse("service/Acme.Shipping/LineItem@1.0[]"), deserialized.Properties[1].Type);
        Assert.Equal(AutomationTypeDescriptor.NullableDateTime, deserialized.Properties[2].Type);
    }

    [Fact]
    public void Deserialize_MalformedInputs_ThrowExpectedExceptions()
    {
        Assert.Throws<ArgumentException>(() => AutomationTypeSerializer.Deserialize(""));
        Assert.Throws<ArgumentException>(() => AutomationTypeSerializer.Deserialize("   "));
        Assert.Throws<ArgumentException>(() => AutomationTypeSerializer.DeserializeStructured(""));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("12345"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"kind\":\"primitive\"}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("\"\""));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": 123}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": \"string\", \"kind\": 123}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": \"string\", \"isNullable\": \"yes\"}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": \"collection\", \"kind\": \"collection\"}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": \"collection\", \"elementType\": 123}"));
        Assert.Throws<JsonException>(() => AutomationTypeSerializer.Deserialize("{\"typeId\": \"string\", \"kind\": \"notAKind\"}"));

        // Object with string elementType and serviceId/typeName without typeId
        var fromCompactElement = AutomationTypeSerializer.Deserialize("{\"kind\":\"collection\",\"elementType\":\"int?\"}");
        Assert.Equal("int?[]", fromCompactElement.ToCanonicalString());

        var fromServiceAndName = AutomationTypeSerializer.Deserialize("{\"serviceId\":\"Acme.Svc\",\"typeName\":\"Record\",\"schemaVersion\":\"1.0\"}");
        Assert.Equal("service/Acme.Svc/Record@1.0", fromServiceAndName.ToCanonicalString());
    }

    [Fact]
    public void TypesJsonSchema_ExistsAndIsValidJsonDraft202012()
    {
        string repoRoot = FindRepoRoot();
        string typesSchemaPath = Path.Combine(repoRoot, "docs", "schemas", "v0.1", "types.json");
        string graphSchemaPath = Path.Combine(repoRoot, "docs", "schemas", "v0.1", "graph.json");

        Assert.True(File.Exists(typesSchemaPath), $"Expected schema file at {typesSchemaPath}");
        Assert.True(File.Exists(graphSchemaPath), $"Expected schema file at {graphSchemaPath}");

        using var typesDoc = JsonDocument.Parse(File.ReadAllText(typesSchemaPath));
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", typesDoc.RootElement.GetProperty("$schema").GetString());
        Assert.Equal("https://automaui.tech/schemas/v0.1/types.json", typesDoc.RootElement.GetProperty("$id").GetString());
        Assert.True(typesDoc.RootElement.TryGetProperty("$defs", out var defs));
        Assert.True(defs.TryGetProperty("typeDescriptor", out _));
        Assert.True(defs.TryGetProperty("structuredTypeDescriptor", out _));

        using var graphDoc = JsonDocument.Parse(File.ReadAllText(graphSchemaPath));
        var nodeProps = graphDoc.RootElement
            .GetProperty("properties")
            .GetProperty("nodes")
            .GetProperty("items")
            .GetProperty("properties");

        Assert.True(nodeProps.TryGetProperty("inputs", out _));
        Assert.True(nodeProps.TryGetProperty("outputs", out _));
        Assert.True(nodeProps.TryGetProperty("outputType", out _));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AutoMAUI.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
