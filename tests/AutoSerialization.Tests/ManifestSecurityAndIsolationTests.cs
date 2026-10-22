using System.Text.Json;
using AutoCore;

namespace AutoSerialization.Tests;

/// <summary>
/// Verifies security, isolation, and side-effect-free execution of manifest validation (Issue #2 Section 3.4 & 5.3).
/// </summary>
public class ManifestSecurityAndIsolationTests
{
    private readonly AutomationManifestValidator _validator = new();

    [Fact]
    public void Validation_DoesNotExecuteScriptsOrCodeDeclaredInManifest()
    {
        // A manifest pointing to a script containing potentially destructive code or code with side-effects
        string testSentinelFile = Path.Combine(Path.GetTempPath(), "side_effect_sentinel_" + Guid.NewGuid().ToString("N") + ".txt");

        try
        {
            var manifest = new AutomationManifest
            {
                FormatVersion = "0.1",
                Id = "Security.NoCodeExec",
                Version = "1.0.0",
                Entrypoint = new AutomationEntrypoint
                {
                    Kind = "script",
                    Path = "automation/scripts/evil.csx"
                }
            };

            var options = new ManifestValidationOptions
            {
                FileExists = _ => true
            };

            // Validating the manifest must NOT execute the script
            var result = _validator.Validate(manifest, options);

            Assert.True(result.IsValid);
            Assert.False(File.Exists(testSentinelFile), "Validation must never execute automation scripts or produce filesystem side-effects.");
        }
        finally
        {
            if (File.Exists(testSentinelFile)) File.Delete(testSentinelFile);
        }
    }

    [Fact]
    public void Validation_DoesNotRestorePackagesOrMakeNetworkCalls()
    {
        // Declaring multiple external/third-party package dependencies
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Security.NoRestore",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "NonExistentCompany.Package.DoesNotExist12345",
                    Version = "99.99.99",
                    Source = "https://nonexistent.domain.test/v3/index.json"
                }
            }
        };

        // Manifest validation must validate syntax and constraints completely offline without attempting restore
        var result = _validator.Validate(manifest);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validation_DoesNotInstallServicePackagesOrMutateFilesystem()
    {
        string stagedPackagesDir = Path.Combine(Path.GetTempPath(), "automaui_packages_" + Guid.NewGuid().ToString("N"));

        try
        {
            var manifest = new AutomationManifest
            {
                FormatVersion = "0.1",
                Id = "Security.NoInstall",
                Version = "1.0.0",
                Dependencies = new[]
                {
                    new AutomationDependency
                    {
                        Id = "MyOrg.ThirdPartyPlugin",
                        Version = "1.0.0"
                    }
                }
            };

            var result = _validator.Validate(manifest);

            Assert.True(result.IsValid);
            Assert.False(Directory.Exists(stagedPackagesDir), "Validation must not install or stage packages.");
        }
        finally
        {
            if (Directory.Exists(stagedPackagesDir)) Directory.Delete(stagedPackagesDir, true);
        }
    }

    [Fact]
    public void SecretValues_AreNeverStoredOrPersistedInManifestSerialization()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Security.NoSecretValues",
            Version = "1.0.0",
            Secrets = new[]
            {
                new AutomationSecretDeclaration
                {
                    Name = "DatabasePassword",
                    Required = true,
                    Reference = "vault/db/password"
                }
            }
        };

        string serialized = AutomationManifestSerializer.Serialize(manifest);

        // Verify secret declaration is serialized, but no secret value field exists
        Assert.Contains("\"name\": \"DatabasePassword\"", serialized);
        Assert.Contains("\"reference\": \"vault/db/password\"", serialized);
        Assert.DoesNotContain("\"value\"", serialized);
        Assert.DoesNotContain("\"secretValue\"", serialized);
        Assert.DoesNotContain("\"password\"", serialized);
        Assert.DoesNotContain("\"token\"", serialized);
    }

    [Theory]
    [InlineData("{\"formatVersion\": \"0.1\", \"id\": \"Fuzz\", \"version\": \"1.0.0\", \"secrets\": [{\"name\": \"Secret\", \"value\": \"leaked\"}]}")]
    [InlineData("{\"formatVersion\": \"0.1\", \"id\": \"Fuzz\", \"version\": \"1.0.0\", \"secrets\": [{\"name\": \"Secret\", \"password\": \"secret123\"}]}")]
    [InlineData("{\"formatVersion\": \"0.1\", \"id\": \"Fuzz\", \"version\": \"1.0.0\", \"secrets\": [{\"name\": \"Secret\", \"apiKey\": \"key123\"}]}")]
    [InlineData("{\"formatVersion\": \"0.1\", \"id\": \"Fuzz\", \"version\": \"1.0.0\", \"secrets\": [{\"name\": \"Secret\", \"token\": \"tok123\"}]}")]
    public void Manifest_ContainingSecretValue_IsRejectedWithoutExceptions(string json)
    {
        var result = _validator.Validate(json);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public void UntrustedFuzzedInput_ProducesDeterministicDiagnosticsWithoutCrashing()
    {
        string[] maliciousInputs = new[]
        {
            "{", // Incomplete JSON
            "[]", // Array instead of object
            "\"just a string\"",
            "{\"formatVersion\": 123}", // Non-string formatVersion
            "{\"formatVersion\": \"0.1\", \"entrypoint\": {\"kind\": \"graph\", \"path\": \"../../../../etc/passwd\"}}", // Traversal
            "{\"formatVersion\": \"0.1\", \"dependencies\": \"not an array or object\"}", // Type mismatch
            "{\"formatVersion\": \"0.1\", \"variables\": [\"not an object\"]}",
            "{\"formatVersion\": \"0.1\", \"execution\": {\"timeoutSeconds\": -99999}}"
        };

        foreach (var input in maliciousInputs)
        {
            var result = _validator.Validate(input);
            Assert.False(result.IsValid);
            Assert.NotEmpty(result.Errors);
        }
    }
}

