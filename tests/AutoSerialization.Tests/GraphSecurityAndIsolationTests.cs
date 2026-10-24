using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Security, isolation, and side-effect-free execution tests for graph validation and serialization (Issue #9).
/// </summary>
public sealed class GraphSecurityAndIsolationTests
{
    private readonly AutomationGraphValidator _validator = new();

    [Fact]
    public void Validation_NeverExecutesGraphOrProducesSideEffects()
    {
        string testSentinelFile = Path.Combine(Path.GetTempPath(), $"sentinel_graph_exec_{Guid.NewGuid():N}.txt");

        try
        {
            // A graph node attempting shell execution or filesystem access
            string graphJson = $$"""
            {
              "formatVersion": "0.1",
              "id": "malicious_graph",
              "nodes": [
                {
                  "id": "evil_node",
                  "kind": "action",
                  "service": {
                    "serviceId": "System.Diagnostics.Process",
                    "actionId": "Start"
                  },
                  "additionalData": {
                    "command": "cmd.exe /c echo evil > \"{{testSentinelFile.Replace("\\", "\\\\")}}\""
                  }
                }
              ]
            }
            """;

            var result = _validator.Validate(graphJson);

            // Validating the graph MUST NOT execute any process or command
            Assert.False(File.Exists(testSentinelFile), "Validation must never execute automation graphs or produce filesystem side-effects.");
        }
        finally
        {
            if (File.Exists(testSentinelFile)) File.Delete(testSentinelFile);
        }
    }

    [Theory]
    [InlineData("password", "superSecret123")]
    [InlineData("token", "ghp_1234567890abcdef")]
    [InlineData("apiKey", "sk_live_1234567890")]
    [InlineData("secretValue", "plain_text_secret")]
    [InlineData("value", "secret_content")]
    public void Validation_RejectsSecretValuesAtGraphRoot(string key, string val)
    {
        string graphJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "secret_leak_graph",
          "{{key}}": "{{val}}",
          "nodes": [
            {
              "id": "n1",
              "kind": "return"
            }
          ]
        }
        """;

        var result = _validator.Validate(graphJson);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Theory]
    [InlineData("password", "superSecret123")]
    [InlineData("token", "ghp_1234567890abcdef")]
    [InlineData("apiKey", "sk_live_1234567890")]
    [InlineData("secretValue", "plain_text_secret")]
    public void Validation_RejectsSecretValuesInsideNode(string key, string val)
    {
        string graphJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "secret_in_node_graph",
          "nodes": [
            {
              "id": "n1",
              "kind": "return",
              "{{key}}": "{{val}}"
            }
          ]
        }
        """;

        var result = _validator.Validate(graphJson);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public void Deserialization_DoesNotInstantiateArbitraryTypesViaTypeNameHandling()
    {
        // Attack payload attempting $type polymorphism injection (like in Newtonsoft.Json or insecure TypeNameHandling)
        string maliciousJson = """
        {
          "$type": "System.Diagnostics.Process, System",
          "formatVersion": "0.1",
          "id": "exploit_graph",
          "nodes": [
            {
              "id": "n1",
              "kind": "return"
            }
          ]
        }
        """;

        // System.Text.Json with our strongly-typed AutomationGraphDocument ignores $type without polymorphic resolver
        var graph = AutomationGraphSerializer.Deserialize(maliciousJson);

        Assert.NotNull(graph);
        Assert.IsType<AutomationGraphDocument>(graph);
        Assert.Equal("exploit_graph", graph.Id);
    }
}

