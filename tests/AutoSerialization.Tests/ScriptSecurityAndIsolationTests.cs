using AutoCore;
using AutoSerialization;
using Xunit;

namespace AutoSerialization.Tests;

public sealed class ScriptSecurityAndIsolationTests
{
    private readonly AutomationScriptValidator _validator = new();

    [Fact]
    public void Validation_NeverExecutesScriptOrProducesSideEffects()
    {
        string testSentinelFile = Path.Combine(Path.GetTempPath(), $"sentinel_script_exec_{Guid.NewGuid():N}.txt");

        try
        {
            // A script node attempting shell execution or filesystem access
            string scriptJson = $$"""
            {
              "formatVersion": "0.1",
              "id": "malicious_script",
              "nodes": [
                {
                  "id": "evil_step",
                  "kind": "action",
                  "service": {
                    "serviceId": "System.Diagnostics.Process",
                    "actionId": "Start"
                  },
                  "parameters": {
                    "command": "cmd.exe /c echo evil > \"{{testSentinelFile.Replace("\\", "\\\\")}}\""
                  }
                }
              ]
            }
            """;

            var result = _validator.Validate(scriptJson);

            // Validating the script MUST NOT execute any process or command
            Assert.False(File.Exists(testSentinelFile), "Validation must never execute automation scripts or produce filesystem side-effects.");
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
    public void Validation_RejectsSecretValuesAtScriptRoot(string key, string val)
    {
        string scriptJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "secret_leak_script",
          "{{key}}": "{{val}}",
          "nodes": [
            {
              "id": "s1",
              "kind": "action",
              "service": "Acme/Work"
            }
          ]
        }
        """;

        var result = _validator.Validate(scriptJson);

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
        string scriptJson = $$"""
        {
          "formatVersion": "0.1",
          "id": "secret_in_node",
          "nodes": [
            {
              "id": "s1",
              "kind": "action",
              "service": "Acme/Work",
              "{{key}}": "{{val}}"
            }
          ]
        }
        """;

        var result = _validator.Validate(scriptJson);

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public void SecretReferences_AllowedAsNamedReferences_WithoutSecretValues()
    {
        // A valid script referencing a declared secret by name only (no values embedded)
        string scriptJson = """
        {
          "formatVersion": "0.1",
          "id": "secret_reference_script",
          "nodes": [
            {
              "id": "auth_step",
              "kind": "action",
              "service": {
                "serviceId": "Acme.Auth",
                "actionId": "Login"
              },
              "parameters": {
                "apiKey": { "secret": "ErpApiKey" }
              }
            }
          ]
        }
        """;

        var result = _validator.Validate(scriptJson);

        Assert.True(result.IsValid);
        Assert.Empty(result.Diagnostics);

        var script = AutomationScriptSerializer.Deserialize(scriptJson);
        Assert.NotNull(script.Nodes[0].Parameters);
        var param = script.Nodes[0].Parameters!["apiKey"];
        Assert.True(param.IsSecretReference);
        Assert.Equal("ErpApiKey", param.Secret);
        Assert.Null(param.Value);
    }
}

