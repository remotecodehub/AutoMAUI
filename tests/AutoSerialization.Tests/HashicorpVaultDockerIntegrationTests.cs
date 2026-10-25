using AutoCore;
using AutoPackages.Abstractions.Context;
using AutoSerialization.Context;
using AutoSerialization.Secrets;
using AutoSerialization.Secrets.Providers.HashicorpVault;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Real integration tests against an ephemeral HashiCorp Vault container
/// running hashicorp/vault:latest (Vault 2.2).
/// Tests are deterministic, dynamically assigned ports, self-contained,
/// and assert security masking without leaking secrets to test output.
/// </summary>
public class HashicorpVaultDockerIntegrationTests : IAsyncLifetime
{
    private const string SyntheticErpToken = "automaui-synthetic-erp-token-9988";
    private const string SyntheticDbPassword = "automaui-synthetic-db-pass-7766";
    private const string SyntheticSingleValue = "automaui-synthetic-val-5544";

    private VaultTestContainer? _vaultContainer;
    private bool _dockerAvailable;

    public async ValueTask InitializeAsync()
    {
        _dockerAvailable = VaultTestContainer.IsDockerAvailable();
        if (!_dockerAvailable)
        {
            return;
        }

        _vaultContainer = new VaultTestContainer();
        await _vaultContainer.StartAsync();

        // Seed synthetic test secrets in real Vault container
        await _vaultContainer.WriteSecretKv2Async("erp", new Dictionary<string, string>
        {
            ["api-key"] = SyntheticErpToken,
            ["client-id"] = "client-acme-123"
        });

        await _vaultContainer.WriteSecretKv2Async("database/credentials", new Dictionary<string, string>
        {
            ["password"] = SyntheticDbPassword
        });

        await _vaultContainer.WriteSecretKv2Async("single-key-secret", new Dictionary<string, string>
        {
            ["value"] = SyntheticSingleValue
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_vaultContainer != null)
        {
            await _vaultContainer.DisposeAsync();
        }
    }

    [Fact]
    public async Task RealVault_ResolvesKnownSecret_WithExplicitKey()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = _vaultContainer.RootToken
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp#api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(SyntheticErpToken, result.Value);
        Assert.Null(result.Diagnostic);

        // Security assertion: result.ToString() MUST NOT expose the secret value
        string resultStr = result.ToString();
        Assert.DoesNotContain(SyntheticErpToken, resultStr);
        Assert.Contains("[REDACTED]", resultStr);
    }

    [Fact]
    public async Task RealVault_ResolvesKnownSecret_WithInferredPathKey()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = _vaultContainer.RootToken
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp/api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(SyntheticErpToken, result.Value);
    }

    [Fact]
    public async Task RealVault_ResolvesSingleKeySecret()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = _vaultContainer.RootToken
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("SingleSecret", "vault/single-key-secret");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(SyntheticSingleValue, result.Value);
    }

    [Fact]
    public async Task RealVault_MissingSecret_Returns404_AndSEC001Diagnostic()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = _vaultContainer.RootToken
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("NonExistent", "vault/path/to/missing");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.NotFound, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretNotFound, result.Diagnostic.Code);
    }

    [Fact]
    public async Task RealVault_InvalidToken_Returns403_AndSEC003Diagnostic()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = "hvs.definitely-invalid-vault-token-xyz"
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp#api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.AuthenticationFailed, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretAuthenticationFailed, result.Diagnostic.Code);
    }

    [Fact]
    public async Task RealVault_VaultUnavailable_ReturnsSEC002Diagnostic()
    {
        // Points to an unreachable port on localhost
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://127.0.0.1:1"),
            Token = "dummy-token",
            Timeout = TimeSpan.FromSeconds(2)
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp#api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.ProviderUnavailable, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretProviderUnavailable, result.Diagnostic.Code);
    }

    [Fact]
    public async Task RealVault_EndToEnd_WithSecretStore_And_ExecutionContext()
    {
        SkipIfDockerUnavailable();

        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = _vaultContainer!.EndpointUrl,
            Token = _vaultContainer.RootToken
        };

        using var provider = new HashicorpVaultSecretProvider(config);
        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ErpApiKey", Reference = "vault/erp#api-key", Required = true },
            new() { Name = "DbPassword", Reference = "vault/database/credentials#password", Required = true },
            new() { Name = "OptionalMissing", Reference = "vault/missing/key", Required = false }
        };

        var masker = new SecretMasker();
        var secretStore = new AutomationSecretStore(declarations, registry, masker);
        var variableStore = new AutomationVariableStore();

        using var tempDir = new TempDirectoryFixture();
        var context = new AutomationExecutionContext(tempDir.Path, variableStore, secretStore);

        // 1. Resolve required secret 1
        var erpToken = await context.Secrets.ResolveSecretAsync("ErpApiKey");
        Assert.Equal(SyntheticErpToken, erpToken);

        // 2. Resolve required secret 2
        var dbPass = await context.Secrets.ResolveSecretAsync("DbPassword");
        Assert.Equal(SyntheticDbPassword, dbPass);

        // 3. Resolve optional missing secret (should return null without error diagnostic)
        var opt = await context.Secrets.ResolveSecretAsync("OptionalMissing");
        Assert.Null(opt);
        Assert.DoesNotContain(secretStore.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);

        // 4. Security checks: Masker has captured resolved secrets
        Assert.True(masker.ContainsSecret($"A message with {SyntheticErpToken}"));
        Assert.True(masker.ContainsSecret($"Another log with {SyntheticDbPassword}"));

        string testLog = $"Connecting with token={SyntheticErpToken} and pass={SyntheticDbPassword}";
        string maskedLog = masker.Mask(testLog);
        Assert.DoesNotContain(SyntheticErpToken, maskedLog);
        Assert.DoesNotContain(SyntheticDbPassword, maskedLog);
        Assert.Equal("Connecting with token=*** and pass=***", maskedLog);

        // 5. Diagnostics must never contain the test secrets
        foreach (var diag in secretStore.Diagnostics)
        {
            Assert.DoesNotContain(SyntheticErpToken, diag.Message);
            Assert.DoesNotContain(SyntheticDbPassword, diag.Message);
        }
    }

    private void SkipIfDockerUnavailable()
    {
        if (!_dockerAvailable)
        {
            Assert.Skip("Docker is not running on this machine. Real Vault integration tests require Docker.");
        }
    }
}
