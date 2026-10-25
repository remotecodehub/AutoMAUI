using System.Text.Json;
using AutoCore;
using AutoSerialization.Secrets;
using Xunit;

namespace AutoSerialization.Tests;

public class SecretModelAndDeclarationTests
{
    private readonly AutomationManifestValidator _manifestValidator = new();
    private readonly AutomationSecretValidator _secretValidator = new();

    [Fact]
    public void SecretReference_Parse_DefaultToLogicalName_WhenNoReferenceProvided()
    {
        var reference = SecretReference.Parse("ErpApiKey");

        Assert.Equal("ErpApiKey", reference.LogicalName);
        Assert.Equal("ErpApiKey", reference.Path);
        Assert.Null(reference.Key);
        Assert.Null(reference.ProviderHint);
        Assert.True(reference.Required);
    }

    [Fact]
    public void SecretReference_Parse_PrefixFormat_ExtractsProviderAndPath()
    {
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp/api-key", required: true, description: "ERP key");

        Assert.Equal("ErpApiKey", reference.LogicalName);
        Assert.Equal("erp/api-key", reference.Path);
        Assert.Null(reference.Key);
        Assert.Equal("vault", reference.ProviderHint);
        Assert.Equal("vault/erp/api-key", reference.RawReference);
        Assert.True(reference.Required);
        Assert.Equal("ERP key", reference.Description);
    }

    [Fact]
    public void SecretReference_Parse_UriSchemeFormat_ExtractsSchemePathAndFragmentKey()
    {
        var reference = SecretReference.Parse("DbPassword", "vault://database/credentials#password");

        Assert.Equal("DbPassword", reference.LogicalName);
        Assert.Equal("database/credentials", reference.Path);
        Assert.Equal("password", reference.Key);
        Assert.Equal("vault", reference.ProviderHint);
    }

    [Fact]
    public void SecretReference_Parse_FragmentFormat_ExtractsKey()
    {
        var reference = SecretReference.Parse("StripeSecret", "vault/payments#secret_key");

        Assert.Equal("StripeSecret", reference.LogicalName);
        Assert.Equal("payments", reference.Path);
        Assert.Equal("secret_key", reference.Key);
        Assert.Equal("vault", reference.ProviderHint);
    }

    [Fact]
    public void SecretReference_Parse_PlainPathWithKeyFragment()
    {
        var reference = SecretReference.Parse("ApiKey", "api/tokens#primary");

        Assert.Equal("ApiKey", reference.LogicalName);
        Assert.Equal("api/tokens", reference.Path);
        Assert.Equal("primary", reference.Key);
        Assert.Null(reference.ProviderHint);
    }

    [Theory]
    [InlineData("valid/path")]
    [InlineData("vault://valid/path#key")]
    [InlineData("simple_secret")]
    [InlineData("nested/deep/path/to/key")]
    public void SecretReference_IsValidReference_ReturnsTrue_ForValidInputs(string refStr)
    {
        Assert.True(SecretReference.IsValidReference(refStr));
    }

    [Theory]
    [InlineData("path\\with\\backslash")]
    [InlineData("path/with/../traversal")]
    [InlineData("path/with/\0null")]
    public void SecretReference_IsValidReference_ReturnsFalse_ForDangerousInputs(string refStr)
    {
        Assert.False(SecretReference.IsValidReference(refStr));
    }

    [Fact]
    public void SecretReference_Throws_WhenLogicalNameIsEmpty()
    {
        Assert.Throws<ArgumentException>(() => SecretReference.Parse(""));
        Assert.Throws<ArgumentException>(() => SecretReference.Parse("   "));
    }

    [Fact]
    public void SecretReference_FromDeclaration_PopulatesPropertiesCorrectly()
    {
        var decl = new AutomationSecretDeclaration
        {
            Name = "ErpApiKey",
            Reference = "vault/erp/api-key",
            Required = false,
            Description = "ERP secret token"
        };

        var reference = SecretReference.FromDeclaration(decl);

        Assert.Equal("ErpApiKey", reference.LogicalName);
        Assert.Equal("erp/api-key", reference.Path);
        Assert.Equal("vault", reference.ProviderHint);
        Assert.False(reference.Required);
        Assert.Equal("ERP secret token", reference.Description);
    }

    [Fact]
    public void Manifest_Serialization_RoundTrips_SecretDeclarations()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Acme.SecretsTest",
            Version = "1.0.0",
            Name = "Secrets Test Automation",
            Secrets = new List<AutomationSecretDeclaration>
            {
                new()
                {
                    Name = "ErpApiKey",
                    Required = true,
                    Reference = "vault/erp/api-key",
                    Description = "Primary ERP API key"
                },
                new()
                {
                    Name = "OptionalSecret",
                    Required = false,
                    Reference = "vault://custom/opt#key"
                }
            }
        };

        string json = AutomationManifestSerializer.Serialize(manifest);

        // Deserialization check
        var roundTripped = AutomationManifestSerializer.Deserialize(json);
        Assert.NotNull(roundTripped);
        Assert.Equal(2, roundTripped.Secrets.Count);

        var erp = roundTripped.Secrets.First(s => s.Name == "ErpApiKey");
        Assert.True(erp.Required);
        Assert.Equal("vault/erp/api-key", erp.Reference);
        Assert.Equal("Primary ERP API key", erp.Description);

        var opt = roundTripped.Secrets.First(s => s.Name == "OptionalSecret");
        Assert.False(opt.Required);
        Assert.Equal("vault://custom/opt#key", opt.Reference);
    }

    [Fact]
    public void Manifest_Deserialization_Supports_ObjectDictionaryFormat()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "Acme.DictionarySecrets",
          "version": "1.0.0",
          "secrets": {
            "DbPassword": {
              "reference": "vault/database/creds#password",
              "required": true,
              "description": "DB connection password"
            },
            "ApiToken": {
              "reference": "vault/api/token",
              "required": false
            }
          }
        }
        """;

        var manifest = AutomationManifestSerializer.Deserialize(json);
        Assert.NotNull(manifest);
        Assert.Equal(2, manifest.Secrets.Count);

        var db = manifest.Secrets.First(s => s.Name == "DbPassword");
        Assert.True(db.Required);
        Assert.Equal("vault/database/creds#password", db.Reference);
        Assert.Equal("DB connection password", db.Description);

        var api = manifest.Secrets.First(s => s.Name == "ApiToken");
        Assert.False(api.Required);
        Assert.Equal("vault/api/token", api.Reference);
    }

    [Fact]
    public void Manifest_Validation_Rejects_ManifestWithSecretValue()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "Acme.InvalidSecrets",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "ErpApiKey",
              "required": true,
              "value": "super-secret-plain-text"
            }
          ]
        }
        """;

        var result = _manifestValidator.Validate(json);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Theory]
    [InlineData("secretValue")]
    [InlineData("password")]
    [InlineData("token")]
    [InlineData("apiKey")]
    [InlineData("credential")]
    public void Manifest_Validation_Rejects_AllForbiddenSecretFieldNames(string fieldName)
    {
        string json = $$"""
        {
          "formatVersion": "0.1",
          "id": "Acme.ForbiddenFieldSecrets",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "ErpSecret",
              "required": true,
              "{{fieldName}}": "leaked-secret"
            }
          ]
        }
        """;

        var result = _manifestValidator.Validate(json);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public void Manifest_Validation_Rejects_DuplicateSecretNames()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Acme.DuplicateSecrets",
            Version = "1.0.0",
            Secrets = new List<AutomationSecretDeclaration>
            {
                new() { Name = "SharedSecret", Reference = "vault/path1" },
                new() { Name = "SharedSecret", Reference = "vault/path2" }
            }
        };

        var result = _manifestValidator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateSecretDeclaration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123InvalidStart")]
    [InlineData("has-dash")]
    [InlineData("has.dot")]
    [InlineData("has space")]
    public void Manifest_Validation_Rejects_InvalidSecretIdentifiers(string invalidName)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Acme.InvalidIdentifierSecrets",
            Version = "1.0.0",
            Secrets = new List<AutomationSecretDeclaration>
            {
                new() { Name = invalidName, Reference = "vault/path" }
            }
        };

        var result = _manifestValidator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidSecretDeclaration);
    }

    [Fact]
    public void AutomationSecretValidator_Standalone_DetectsInvalidReferences()
    {
        var secrets = new List<AutomationSecretDeclaration>
        {
            new() { Name = "GoodSecret", Reference = "vault/good/path" },
            new() { Name = "BadSecret", Reference = "vault/path/../escaping" }
        };

        var result = _secretValidator.Validate(secrets);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == SecretDiagnosticCodes.InvalidSecretReference && e.Path == "BadSecret");
    }

    [Fact]
    public void AutomationSecretValidator_IsDisallowedSecretPropertyName_IdentifiesForbiddenNames()
    {
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("value"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("secretValue"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("password"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("token"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("apiKey"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("credential"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("secret"));

        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("name"));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("reference"));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("required"));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("description"));
    }
}
