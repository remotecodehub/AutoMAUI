using System.Text.Json;
using AutoCore;

namespace AutoSerialization.Tests;

public class ManifestValidatorTests
{
    private readonly AutomationManifestValidator _validator = new();

    #region Positive Tests

    [Fact]
    public void Validate_ValidManifest_WithRequiredFieldsOnly_Succeeds()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "MyOrg.SampleAutomation",
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_ValidComprehensiveManifest_Succeeds()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Enterprise.Finance.InvoiceApproval",
            Version = "2.4.1",
            Name = "Invoice Approval Flow",
            Description = "Multi-step invoice approval process",
            Authors = new[] { "Dev Team" },
            Tags = new[] { "finance", "automation" },
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = "automation/graph.json",
                Description = "Main approval graph"
            },
            Execution = new AutomationExecutionSettings
            {
                TimeoutSeconds = 1200,
                Concurrency = 1,
                TargetFramework = "net10.0"
            },
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "Enterprise.Services.DocumentStore",
                    Version = "[2.0.0, 3.0.0)",
                    Source = "https://nuget.enterprise.local/v3/index.json"
                },
                new AutomationDependency
                {
                    Id = "ThirdParty.NotificationService",
                    Version = ">= 1.5.0"
                }
            },
            Variables = new[]
            {
                new AutomationVariableDeclaration
                {
                    Name = "MaxApprovalLimit",
                    Type = "decimal",
                    DefaultValue = 5000.00
                }
            },
            Environment = new[]
            {
                new AutomationEnvironmentVariableDeclaration
                {
                    Name = "FINANCE_API_URL",
                    Required = true
                }
            },
            Secrets = new[]
            {
                new AutomationSecretDeclaration
                {
                    Name = "FinanceApiKey",
                    Required = true,
                    Reference = "vault/finance/api-key"
                }
            },
            Assets = new[]
            {
                new AutomationAssetDeclaration
                {
                    Name = "ApprovalPolicyDoc",
                    Path = "assets/policy.pdf",
                    ContentType = "application/pdf"
                }
            }
        };

        var options = new ManifestValidationOptions
        {
            FileExists = path => path == "automation/graph.json" || path == "assets/policy.pdf"
        };

        var result = _validator.Validate(manifest, options);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData("graph", "automation/graph.json")]
    [InlineData("script", "automation/scripts/main.csx")]
    [InlineData("script", "scripts/run.py")]
    [InlineData("script", "scripts/job.sh")]
    public void Validate_SupportedEntrypointKinds_Succeeds(string kind, string path)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "KindTest",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = kind,
                Path = path
            }
        };

        var options = new ManifestValidationOptions
        {
            FileExists = _ => true
        };

        var result = _validator.Validate(manifest, options);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ThirdPartyServicePackages_WithoutAllowlist_Succeeds()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "ThirdPartyTest",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = "CustomOrg.TextAnalyzer", Version = "1.0.0" },
                new AutomationDependency { Id = "OpenSource.OcrEngine", Version = "[2.1.0, 3.0.0)" },
                new AutomationDependency { Id = "Acme.CloudConnector", Version = ">= 4.0.0" },
                new AutomationDependency { Id = "Community.Plugins.Excel", Version = "1.0.*" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_VariousVersionConstraintFormats_Succeeds()
    {
        var constraints = new[]
        {
            "1.0.0",
            "0.1.0-beta.1",
            "[1.0.0]",
            "[1.0.0, 2.0.0]",
            "[1.0.0, 2.0.0)",
            "(1.0.0, 2.0.0)",
            "[1.0.0, )",
            "(, 2.0.0]",
            "1.0.*",
            ">= 1.0.0",
            "> 1.0.0",
            "<= 2.0.0",
            "< 2.0.0",
            "^1.0.0",
            "~1.2"
        };

        int idx = 0;
        var deps = constraints.Select(c => new AutomationDependency
        {
            Id = $"Package.Test{idx++}",
            Version = c
        }).ToArray();

        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "ConstraintTest",
            Version = "1.0.0",
            Dependencies = deps
        };

        var result = _validator.Validate(manifest);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_FormatVersionCompatibility_WithFormatVersionPolicy_Succeeds()
    {
        string json = """
        {
          "formatVersion": "0.1",
          "id": "FormatTest",
          "version": "1.0.0"
        }
        """;

        var result = _validator.Validate(json);

        Assert.True(result.IsValid);
    }

    #endregion

    #region Negative Tests - Missing and Invalid Required Fields

    [Fact]
    public void Validate_MissingPackageIdentity_WhenRequired_ReturnsMissingPackageIdentity()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "",
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest, new ManifestValidationOptions { RequireIdentity = true });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingPackageIdentity);
    }

    [Theory]
    [InlineData("Invalid ID With Spaces")]
    [InlineData("Invalid/Slash")]
    [InlineData("Invalid\\Backslash")]
    [InlineData("Invalid..DoubleDots")]
    [InlineData("-starts-with-hyphen")]
    public void Validate_InvalidPackageIdentity_ReturnsInvalidPackageIdentity(string invalidId)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = invalidId,
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidPackageIdentity);
    }

    [Fact]
    public void Validate_MissingPackageVersion_WhenRequired_ReturnsMissingPackageVersion()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = ""
        };

        var result = _validator.Validate(manifest, new ManifestValidationOptions { RequireIdentity = true });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingPackageVersion);
    }

    [Theory]
    [InlineData("invalid-version")]
    [InlineData("v1.0")]
    [InlineData("1.0.0.0.0")]
    [InlineData("not a version")]
    public void Validate_InvalidPackageVersion_ReturnsInvalidPackageVersion(string invalidVersion)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = invalidVersion
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidPackageVersion);
    }

    [Fact]
    public void Validate_MissingFormatVersion_ReturnsMissingFormatVersion()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "",
            Id = "Valid.Id",
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.MissingFormatVersion);
    }

    [Fact]
    public void Validate_UnsupportedFutureFormatVersion_ReturnsUnsupportedFormatVersion()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.2",
            Id = "Valid.Id",
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.UnsupportedFormatVersion);
    }

    [Fact]
    public void Validate_UnsupportedOlderFormatVersion_ReturnsUnsupportedOlderFormatVersion()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.0",
            Id = "Valid.Id",
            Version = "1.0.0"
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.UnsupportedOlderFormatVersion);
    }

    [Fact]
    public void Validate_IntermediateFormatVersion_ReturnsUnsupportedIntermediateFormatVersion()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.2",
            Id = "Valid.Id",
            Version = "1.0.0"
        };

        var options = new ManifestValidationOptions
        {
            SupportedFormatVersions = new HashSet<string> { "0.1", "0.3" }
        };

        var result = _validator.Validate(manifest, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.UnsupportedIntermediateFormatVersion);
    }

    #endregion

    #region Negative Tests - Entrypoint and Asset Validation

    [Fact]
    public void Validate_UnsupportedEntrypointKind_ReturnsUnsupportedEntrypointKind()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "workflow-diagram",
                Path = "automation/flow.json"
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.UnsupportedEntrypointKind);
    }

    [Fact]
    public void Validate_MissingEntrypointPath_ReturnsInvalidEntrypoint()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = ""
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidEntrypoint);
    }

    [Theory]
    [InlineData("../outside.json")]
    [InlineData("/absolute/path.json")]
    [InlineData("C:/drive/path.json")]
    [InlineData("//unc/share/path.json")]
    public void Validate_UnsafeEntrypointPath_ReturnsInvalidEntrypointPath(string unsafePath)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = unsafePath
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidEntrypointPath);
    }

    [Fact]
    public void Validate_EntrypointFileNotFound_WhenFileExistsProvided_ReturnsEntrypointNotFound()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Entrypoint = new AutomationEntrypoint
            {
                Kind = "graph",
                Path = "automation/missing_graph.json"
            }
        };

        var options = new ManifestValidationOptions
        {
            FileExists = _ => false
        };

        var result = _validator.Validate(manifest, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.EntrypointNotFound);
    }

    [Fact]
    public void Validate_AssetFileNotFound_WhenFileExistsProvided_ReturnsAssetNotFound()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Assets = new[]
            {
                new AutomationAssetDeclaration
                {
                    Name = "MissingTemplate",
                    Path = "assets/missing.docx"
                }
            }
        };

        var options = new ManifestValidationOptions
        {
            FileExists = _ => false
        };

        var result = _validator.Validate(manifest, options);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.AssetNotFound);
    }

    [Theory]
    [InlineData("../escape.docx")]
    [InlineData("/root/file.docx")]
    [InlineData("D:/file.docx")]
    public void Validate_UnsafeAssetPath_ReturnsInvalidAssetPath(string unsafePath)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Assets = new[]
            {
                new AutomationAssetDeclaration
                {
                    Name = "UnsafeAsset",
                    Path = unsafePath
                }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidAssetPath);
    }

    [Fact]
    public void Validate_DuplicateAssetName_ReturnsDuplicateAssetDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Assets = new[]
            {
                new AutomationAssetDeclaration { Name = "SameName", Path = "assets/a.txt" },
                new AutomationAssetDeclaration { Name = "SameName", Path = "assets/b.txt" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateAssetDeclaration);
    }

    [Fact]
    public void Validate_DuplicateAssetPath_ReturnsDuplicateAssetDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Assets = new[]
            {
                new AutomationAssetDeclaration { Name = "Asset1", Path = "assets/shared.txt" },
                new AutomationAssetDeclaration { Name = "Asset2", Path = "assets/shared.txt" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateAssetDeclaration);
    }

    #endregion

    #region Negative Tests - Dependencies

    [Fact]
    public void Validate_SdkReferencedAsServiceDependency_ReturnsSdkReferencedAsServiceDependency()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "AutoPackages.Abstractions",
                    Version = "0.1.0"
                }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SdkReferencedAsServiceDependency);
    }

    [Fact]
    public void Validate_DependencyWithEmptyId_ReturnsInvalidDependency()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = "", Version = "1.0.0" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidDependency);
    }

    [Theory]
    [InlineData("Invalid Package Name With Space")]
    [InlineData("Package/Slash")]
    [InlineData("Package..ConsecutiveDots")]
    public void Validate_DependencyWithInvalidIdSyntax_ReturnsInvalidDependency(string badId)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = badId, Version = "1.0.0" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidDependency);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("not a version!")]
    [InlineData("[2.0.0, 1.0.0]")] // Lower bound > upper bound
    [InlineData("(1.0.0, 1.0.0]")] // Exclusive matching identical bounds
    [InlineData("[1.0.0")] // Unclosed bracket
    public void Validate_MalformedDependencyVersion_ReturnsInvalidDependencyVersion(string badVersion)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = "Valid.Package", Version = badVersion }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidDependencyVersion);
    }

    [Fact]
    public void Validate_DuplicateDependency_ReturnsDuplicateDependency()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = "Acme.Plugin", Version = "1.0.0" },
                new AutomationDependency { Id = "acme.plugin", Version = "1.0.0" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateDependency);
    }

    [Fact]
    public void Validate_ConflictingDependency_ReturnsConflictingDependency()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency { Id = "Acme.Plugin", Version = "1.0.0" },
                new AutomationDependency { Id = "acme.plugin", Version = "2.0.0" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.ConflictingDependency);
    }

    [Fact]
    public void Validate_DependencySource_WithEmbeddedCredentials_ReturnsSecretValueNotAllowed()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Dependencies = new[]
            {
                new AutomationDependency
                {
                    Id = "Acme.Plugin",
                    Version = "1.0.0",
                    Source = "https://user:password@nuget.example.com/v3/index.json"
                }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    #endregion

    #region Negative Tests - Variables and Environment

    [Theory]
    [InlineData("123NumberStart")]
    [InlineData("Invalid Space")]
    [InlineData("var-with-hyphen")]
    public void Validate_InvalidVariableName_ReturnsInvalidVariableDeclaration(string badVar)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Variables = new[]
            {
                new AutomationVariableDeclaration { Name = badVar, Type = "string" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidVariableDeclaration);
    }

    [Fact]
    public void Validate_DuplicateVariableName_ReturnsDuplicateVariableDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Variables = new[]
            {
                new AutomationVariableDeclaration { Name = "Counter", Type = "int" },
                new AutomationVariableDeclaration { Name = "counter", Type = "int" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateVariableDeclaration);
    }

    [Fact]
    public void Validate_UnsupportedVariableType_ReturnsInvalidVariableDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Variables = new[]
            {
                new AutomationVariableDeclaration { Name = "CustomData", Type = "unsupported_type" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidVariableDeclaration);
    }

    [Fact]
    public void Validate_DuplicateEnvironmentVariable_ReturnsDuplicateEnvironmentDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Environment = new[]
            {
                new AutomationEnvironmentVariableDeclaration { Name = "API_KEY_HOST" },
                new AutomationEnvironmentVariableDeclaration { Name = "api_key_host" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateEnvironmentDeclaration);
    }

    #endregion

    #region Negative Tests - Secrets and Strict Secret Value Prohibition

    [Fact]
    public void Validate_DuplicateSecretName_ReturnsDuplicateSecretDeclaration()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Secrets = new[]
            {
                new AutomationSecretDeclaration { Name = "ApiKey" },
                new AutomationSecretDeclaration { Name = "apikey" }
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.DuplicateSecretDeclaration);
    }

    [Theory]
    [InlineData("value")]
    [InlineData("secretValue")]
    [InlineData("password")]
    [InlineData("token")]
    [InlineData("apiKey")]
    public void Validate_SecretContainingSecretValue_ReturnsSecretValueNotAllowed(string secretValueField)
    {
        string jsonWithSecretValue = $$"""
        {
          "formatVersion": "0.1",
          "id": "SecurityViolation",
          "version": "1.0.0",
          "secrets": [
            {
              "name": "DatabasePassword",
              "{{secretValueField}}": "some_secret_credential"
            }
          ]
        }
        """;

        var result = _validator.Validate(jsonWithSecretValue);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    [Fact]
    public void Validate_ManifestRootContainingSecretValueProperty_ReturnsSecretValueNotAllowed()
    {
        string jsonWithRootSecret = """
        {
          "formatVersion": "0.1",
          "id": "SecurityViolation",
          "version": "1.0.0",
          "password": "stored_at_root_violating_rules"
        }
        """;

        var result = _validator.Validate(jsonWithRootSecret);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.SecretValueNotAllowed);
    }

    #endregion

    #region Negative Tests - Execution Settings

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Validate_InvalidTimeoutSeconds_ReturnsInvalidExecutionSettings(int timeout)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Execution = new AutomationExecutionSettings
            {
                TimeoutSeconds = timeout
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidExecutionSettings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_InvalidConcurrency_ReturnsInvalidExecutionSettings(int concurrency)
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Execution = new AutomationExecutionSettings
            {
                Concurrency = concurrency
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidExecutionSettings);
    }

    [Fact]
    public void Validate_EmptyTargetFramework_ReturnsInvalidExecutionSettings()
    {
        var manifest = new AutomationManifest
        {
            FormatVersion = "0.1",
            Id = "Valid.Id",
            Version = "1.0.0",
            Execution = new AutomationExecutionSettings
            {
                TargetFramework = "   "
            }
        };

        var result = _validator.Validate(manifest);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == DiagnosticCodes.InvalidExecutionSettings);
    }

    #endregion
}

