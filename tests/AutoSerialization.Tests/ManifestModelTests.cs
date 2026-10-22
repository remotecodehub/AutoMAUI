using System.Text.Json;
using AutoCore;

namespace AutoSerialization.Tests;

public class ManifestModelTests
{
    [Fact]
    public void Serialize_ValidManifest_ProducesFormattedJson()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Acme.InvoiceProcessing",
            Version = "1.0.0",
            Name = "Invoice Processing Automation",
            Description = "Automated invoice workflow",
            Authors = new[] { "Weslley Murdock" },
            Tags = new[] { "finance", "invoicing" },
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = "automation/graph.json",
                Description = "Main graph"
            },
            Execution = new AutomationExecutionSettings
            {
                TimeoutSeconds = 1800,
                Concurrency = 2,
                TargetFramework = "net10.0"
            },
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "Acme.Services.Pdf",
                    Version = "[1.0.0, 2.0.0)",
                    Source = "https://api.nuget.org/v3/index.json"
                }
            },
            Variables = new[]
            {
                new AutomationVariableDeclaration
                {
                    Name = "BatchSize",
                    Type = "int",
                    DefaultValue = 100,
                    Description = "Invoices per batch"
                }
            },
            Environment = new[]
            {
                new AutomationEnvironmentVariableDeclaration
                {
                    Name = "ERP_SERVICE_ENDPOINT",
                    Required = true,
                    Description = "Base ERP URL"
                }
            },
            Secrets = new[]
            {
                new AutomationSecretDeclaration
                {
                    Name = "ErpApiKey",
                    Required = true,
                    Description = "ERP Service API Key"
                }
            },
            Assets = new[]
            {
                new AutomationAssetDeclaration
                {
                    Name = "InvoiceTemplate",
                    Path = "assets/template.docx",
                    ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                }
            }
        };

        string json = AutomationManifestSerializer.Serialize(manifest);

        Assert.NotNull(json);
        Assert.Contains("\"formatVersion\": \"0.1\"", json);
        Assert.Contains("\"id\": \"Acme.InvoiceProcessing\"", json);
        Assert.Contains("\"version\": \"1.0.0\"", json);
        Assert.Contains("\"kind\": \"graph\"", json);
        Assert.Contains("\"path\": \"automation/graph.json\"", json);
        Assert.Contains("\"timeoutSeconds\": 1800", json);
        Assert.Contains("\"Acme.Services.Pdf\"", json);
        Assert.Contains("\"BatchSize\"", json);
        Assert.Contains("\"ERP_SERVICE_ENDPOINT\"", json);
        Assert.Contains("\"ErpApiKey\"", json);
        Assert.Contains("\"InvoiceTemplate\"", json);
    }

    [Fact]
    public void Roundtrip_SerializationDeserialization_PreservesAllData()
    {
        var original = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Company.Payroll",
            Version = "2.1.0",
            Name = "Payroll Processing",
            Description = "Monthly payroll run",
            Authors = new[] { "Author One", "Author Two" },
            Tags = new[] { "payroll", "hr" },
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "script",
                Path = "automation/scripts/payroll.csx",
                Id = "main",
                Description = "Payroll script entrypoint"
            },
            Entrypoints = new[]
            {
                new AutomationEntrypoint
                {
                    Kind = "graph",
                    Path = "automation/fallback.json",
                    Id = "fallback"
                }
            },
            Execution = new AutomationExecutionSettings
            {
                TimeoutSeconds = 3600,
                Concurrency = 4,
                TargetFramework = "net10.0",
                Settings = new Dictionary<string, string> { ["LogLevel"] = "Debug" }
            },
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "ThirdParty.PaymentGateway",
                    Version = ">= 3.0.0",
                    Source = "https://custom.nuget.org/v3/index.json"
                }
            },
            Variables = new[]
            {
                new AutomationVariableDeclaration
                {
                    Name = "DryRun",
                    Type = "bool",
                    DefaultValue = false,
                    Required = true
                }
            },
            Environment = new[]
            {
                new AutomationEnvironmentVariableDeclaration
                {
                    Name = "PAYROLL_ENVIRONMENT",
                    Required = true,
                    DefaultValue = "Production"
                }
            },
            Secrets = new[]
            {
                new AutomationSecretDeclaration
                {
                    Name = "BankingSecretKey",
                    Required = true,
                    Reference = "vault/banking-key"
                }
            },
            Assets = new[]
            {
                new AutomationAssetDeclaration
                {
                    Name = "TaxTable",
                    Path = "assets/tax_rates_2026.csv",
                    ContentType = "text/csv"
                }
            }
        };

        string json = AutomationManifestSerializer.Serialize(original);
        var restored = AutomationManifestSerializer.Deserialize(json);

        Assert.Equal(original.FormatVersion, restored.FormatVersion);
        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Description, restored.Description);
        Assert.Equal(original.Authors, restored.Authors);
        Assert.Equal(original.Tags, restored.Tags);

        Assert.NotNull(restored.Entrypoint);
        Assert.Equal(original.Entrypoint.Kind, restored.Entrypoint.Kind);
        Assert.Equal(original.Entrypoint.Path, restored.Entrypoint.Path);
        Assert.Equal(original.Entrypoint.Id, restored.Entrypoint.Id);
        Assert.Single(restored.Entrypoints);
        Assert.Equal("fallback", restored.Entrypoints[0].Id);

        Assert.NotNull(restored.Execution);
        Assert.Equal(3600, restored.Execution.TimeoutSeconds);
        Assert.Equal(4, restored.Execution.Concurrency);
        Assert.Equal("Debug", restored.Execution.Settings["LogLevel"]);

        Assert.Single(restored.Dependencies);
        Assert.Equal("ThirdParty.PaymentGateway", restored.Dependencies[0].Id);
        Assert.Equal(">= 3.0.0", restored.Dependencies[0].Version);

        Assert.Single(restored.Variables);
        Assert.Equal("DryRun", restored.Variables[0].Name);
        Assert.Equal("bool", restored.Variables[0].Type);

        Assert.Single(restored.Environment);
        Assert.Equal("PAYROLL_ENVIRONMENT", restored.Environment[0].Name);

        Assert.Single(restored.Secrets);
        Assert.Equal("BankingSecretKey", restored.Secrets[0].Name);
        Assert.Equal("vault/banking-key", restored.Secrets[0].Reference);

        Assert.Single(restored.Assets);
        Assert.Equal("TaxTable", restored.Assets[0].Name);
        Assert.Equal("assets/tax_rates_2026.csv", restored.Assets[0].Path);
    }

    [Fact]
    public void Deserialize_DictionaryFormats_ParsesIntoStandardCollections()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "Acme.DictionaryTest",
          "version": "1.0.0",
          "authors": "Single Author",
          "entrypoint": "automation/graph.json",
          "dependencies": {
            "Plugin.A": "1.0.0",
            "Plugin.B": {
              "version": "[2.0.0, 3.0.0)",
              "source": "https://api.nuget.org/v3/index.json"
            }
          },
          "variables": {
            "Mode": {
              "type": "string",
              "defaultValue": "Fast"
            },
            "Retries": 3
          },
          "environment": {
            "ENV_A": "DefaultValueA",
            "ENV_B": {
              "required": true,
              "description": "Required Env"
            }
          },
          "secrets": {
            "VaultSecretA": {
              "required": true,
              "reference": "ref/key"
            }
          },
          "assets": {
            "TemplateFile": "assets/template.docx",
            "ConfigFile": {
              "path": "assets/config.json",
              "description": "Config"
            }
          }
        }
        """;

        var manifest = AutomationManifestSerializer.Deserialize(json);

        Assert.Single(manifest.Authors);
        Assert.Equal("Single Author", manifest.Authors[0]);

        Assert.NotNull(manifest.Entrypoint);
        Assert.Equal("graph", manifest.Entrypoint.Kind);
        Assert.Equal("automation/graph.json", manifest.Entrypoint.Path);

        Assert.Equal(2, manifest.Dependencies.Count);
        Assert.Contains(manifest.Dependencies, d => d.Id == "Plugin.A" && d.Version == "1.0.0");
        Assert.Contains(manifest.Dependencies, d => d.Id == "Plugin.B" && d.Version == "[2.0.0, 3.0.0)");

        Assert.Equal(2, manifest.Variables.Count);
        Assert.Contains(manifest.Variables, v => v.Name == "Mode" && (string?)v.DefaultValue == "Fast");
        Assert.Contains(manifest.Variables, v => v.Name == "Retries");

        Assert.Equal(2, manifest.Environment.Count);
        Assert.Contains(manifest.Environment, e => e.Name == "ENV_A" && e.DefaultValue == "DefaultValueA");
        Assert.Contains(manifest.Environment, e => e.Name == "ENV_B" && e.Required);

        Assert.Single(manifest.Secrets);
        Assert.Equal("VaultSecretA", manifest.Secrets[0].Name);

        Assert.Equal(2, manifest.Assets.Count);
        Assert.Contains(manifest.Assets, a => a.Name == "TemplateFile" && a.Path == "assets/template.docx");
        Assert.Contains(manifest.Assets, a => a.Name == "ConfigFile" && a.Path == "assets/config.json");
    }

    [Fact]
    public void AutomationManifestSchema_GetSchemaJson_ReturnsValidSchemaDocument()
    {
        string schemaJson = AutomationManifestSchema.GetSchemaJson();

        Assert.NotNull(schemaJson);
        Assert.NotEmpty(schemaJson);

        using var doc = JsonDocument.Parse(schemaJson);
        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
        Assert.True(doc.RootElement.TryGetProperty("properties", out var props));
        Assert.True(props.TryGetProperty("formatVersion", out _));
        Assert.True(props.TryGetProperty("id", out _));
        Assert.True(props.TryGetProperty("version", out _));
        Assert.True(props.TryGetProperty("dependencies", out _));
        Assert.True(props.TryGetProperty("secrets", out _));
    }

    [Fact]
    public void TryDeserialize_MalformedJson_ReturnsFalseWithDiagnostic()
    {
        string invalidJson = "{ not valid json at all }";

        bool ok = AutomationManifestSerializer.TryDeserialize(invalidJson, out var manifest, out var diagnostics);

        Assert.False(ok);
        Assert.Null(manifest);
        Assert.False(diagnostics.IsValid);
        Assert.Contains(diagnostics.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJson);
    }

    [Fact]
    public void TryDeserialize_ArrayRoot_ReturnsFalseWithShapeDiagnostic()
    {
        string arrayJson = "[ { \"formatVersion\": \"0.1\" } ]";

        bool ok = AutomationManifestSerializer.TryDeserialize(arrayJson, out var manifest, out var diagnostics);

        Assert.False(ok);
        Assert.Null(manifest);
        Assert.False(diagnostics.IsValid);
        Assert.Contains(diagnostics.Errors, e => e.Code == DiagnosticCodes.InvalidIndexJsonShape);
    }
}

