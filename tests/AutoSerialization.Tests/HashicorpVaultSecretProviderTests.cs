using System.Net;
using System.Text;
using AutoSerialization.Secrets;
using AutoSerialization.Secrets.Providers.HashicorpVault;
using NSubstitute;
using Xunit;

namespace AutoSerialization.Tests;

public class HashicorpVaultSecretProviderTests
{
    [Fact]
    public async Task ResolveSecretAsync_KV2_ResolvesSecretWithExplicitKey()
    {
        string vaultResponse = """
        {
          "data": {
            "data": {
              "api-key": "secret-token-12345",
              "other-field": "not-this-one"
            }
          }
        }
        """;

        var handler = new MockHttpMessageHandler((req, ct) =>
        {
            var authHeader = req.Headers.Authorization?.ToString() ?? (req.Headers.Contains("X-Vault-Token") ? req.Headers.GetValues("X-Vault-Token").First() : null);
            if (!authHeader!.Contains("test-token"))
            {
                throw new InvalidOperationException($"Auth header was: {authHeader}");
            }
            Assert.Equal("/v1/secret/data/erp", req.RequestUri?.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(vaultResponse, Encoding.UTF8, "application/json")
            };
        });

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token",
            MountPath = "secret",
            EngineVersion = VaultEngineVersion.V2
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp#api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("secret-token-12345", result.Value);
        Assert.Null(result.Diagnostic);
    }

    [Fact]
    public async Task ResolveSecretAsync_KV2_InfersKeyFromPath_WhenDirectPathReturns404()
    {
        // When client queries /v1/secret/data/erp/api-key: returns 404
        // Then client queries parent /v1/secret/data/erp: returns 200 with {"api-key": "inferred-val"}
        int queryCount = 0;
        var handler = new MockHttpMessageHandler((req, ct) =>
        {
            queryCount++;
            if (req.RequestUri?.AbsolutePath == "/v1/secret/data/erp/api-key")
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (req.RequestUri?.AbsolutePath == "/v1/secret/data/erp")
            {
                string json = """
                {
                  "data": {
                    "data": {
                      "api-key": "inferred-val"
                    }
                  }
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token",
            MountPath = "secret"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("ErpApiKey", "vault/erp/api-key");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("inferred-val", result.Value);
        Assert.Equal(2, queryCount);
    }

    [Fact]
    public async Task ResolveSecretAsync_KV2_ReturnsSingleKey_WhenNoKeySpecified()
    {
        string vaultResponse = """
        {
          "data": {
            "data": {
              "single-key": "only-value"
            }
          }
        }
        """;

        var handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(vaultResponse, Encoding.UTF8, "application/json")
        });

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("MySecret", "vault/my-secret");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("only-value", result.Value);
    }

    [Fact]
    public async Task ResolveSecretAsync_KV1_ResolvesSecretSuccessfully()
    {
        string vaultResponse = """
        {
          "data": {
            "token": "kv1-secret-value"
          }
        }
        """;

        var handler = new MockHttpMessageHandler((req, ct) =>
        {
            Assert.Equal("/v1/custom-mount/kv1-path", req.RequestUri?.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(vaultResponse, Encoding.UTF8, "application/json")
            };
        });

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token",
            MountPath = "custom-mount",
            EngineVersion = VaultEngineVersion.V1
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("Kv1Secret", "kv1-path");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal("kv1-secret-value", result.Value);
    }

    [Fact]
    public async Task ResolveSecretAsync_NotFound_ReturnsSEC001Diagnostic()
    {
        var handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.NotFound));

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("MissingSecret", "vault/nonexistent");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.NotFound, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretNotFound, result.Diagnostic.Code);
    }

    [Fact]
    public async Task ResolveSecretAsync_AuthFailure_ReturnsSEC003Diagnostic()
    {
        var handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.Forbidden));

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "invalid-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("Secret", "vault/path");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.AuthenticationFailed, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretAuthenticationFailed, result.Diagnostic.Code);
    }

    [Fact]
    public async Task ResolveSecretAsync_NetworkFailure_ReturnsSEC002Diagnostic()
    {
        var handler = new MockHttpMessageHandler((req, ct) => throw new HttpRequestException("Connection refused."));

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("Secret", "vault/path");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.ProviderUnavailable, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretProviderUnavailable, result.Diagnostic.Code);
    }

    [Fact]
    public async Task ResolveSecretAsync_MissingToken_ReturnsSEC005Diagnostic()
    {
        using var client = new HttpClient();
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = null // missing token!
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("Secret", "vault/path");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.ConfigurationInvalid, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretProviderConfigurationInvalid, result.Diagnostic.Code);
    }

    [Fact]
    public async Task ResolveSecretAsync_AmbiguousMultiKeys_ReturnsSEC004Diagnostic()
    {
        string vaultResponse = """
        {
          "data": {
            "data": {
              "key1": "value1",
              "key2": "value2"
            }
          }
        }
        """;

        var handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(vaultResponse, Encoding.UTF8, "application/json")
        });

        using var client = new HttpClient(handler);
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("AmbiguousSecret", "vault/multi");
        var request = new SecretResolutionRequest { Reference = reference };

        var result = await provider.ResolveSecretAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.InvalidReference, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.InvalidSecretReference, result.Diagnostic.Code);
    }

    [Fact]
    public async Task ResolveSecretAsync_PropagatesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var client = new HttpClient();
        var config = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "test-token"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("Secret", "vault/path");
        var request = new SecretResolutionRequest { Reference = reference };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.ResolveSecretAsync(request, cts.Token));
    }

    [Fact]
    public void HashicorpVaultConfiguration_FromEnvironment_ReadsVariablesCorrectly()
    {
        var env = new DictionaryEnvironmentVariableProvider(new Dictionary<string, string?>
        {
            ["VAULT_ADDR"] = "http://10.0.0.1:8200",
            ["VAULT_TOKEN"] = "env-token-xyz",
            ["VAULT_MOUNT"] = "custom-kv",
            ["VAULT_NAMESPACE"] = "admin-ns",
            ["VAULT_SKIP_VERIFY"] = "true",
            ["VAULT_ENGINE_VERSION"] = "v1"
        });

        var config = HashicorpVaultConfiguration.FromEnvironment(env);

        Assert.Equal("http://10.0.0.1:8200/", config.ServerUrl.ToString());
        Assert.Equal("env-token-xyz", config.Token);
        Assert.Equal("custom-kv", config.MountPath);
        Assert.Equal("admin-ns", config.Namespace);
        Assert.True(config.SkipTlsVerification);
        Assert.Equal(VaultEngineVersion.V1, config.EngineVersion);
    }

    [Fact]
    public async Task ResolveSecretAsync_WithMockedVaultClient_ResolvesKV2Secret()
    {
        var client = NSubstitute.Substitute.For<VaultSharp.IVaultClient>();
        var v1 = NSubstitute.Substitute.For<VaultSharp.V1.IVaultClientV1>();
        var secrets = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.ISecretsEngine>();
        var kv = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.IKeyValueSecretsEngine>();
        var kv2 = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.V2.IKeyValueSecretsEngineV2>();

        client.V1.Returns(v1);
        v1.Secrets.Returns(secrets);
        secrets.KeyValue.Returns(kv);
        kv.V2.Returns(kv2);

        var secretData = new VaultSharp.V1.Commons.SecretData
        {
            Data = new Dictionary<string, object>
            {
                ["api-key"] = "mocked-secret-key-42"
            }
        };
        var secret = new VaultSharp.V1.Commons.Secret<VaultSharp.V1.Commons.SecretData>
        {
            Data = secretData
        };

        kv2.ReadSecretAsync("app/credentials", null, "secret").Returns(Task.FromResult(secret));

        var config = new HashicorpVaultConfiguration
        {
            Token = "test-token",
            MountPath = "secret",
            EngineVersion = VaultEngineVersion.V2
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("AppKey", "vault/app/credentials#api-key");
        var result = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = reference });

        Assert.True(result.IsSuccess);
        Assert.Equal("mocked-secret-key-42", result.Value);
    }

    [Fact]
    public async Task ResolveSecretAsync_WithMockedVaultClient_ResolvesKV1Secret()
    {
        var client = NSubstitute.Substitute.For<VaultSharp.IVaultClient>();
        var v1 = NSubstitute.Substitute.For<VaultSharp.V1.IVaultClientV1>();
        var secrets = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.ISecretsEngine>();
        var kv = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.IKeyValueSecretsEngine>();
        var kv1 = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.V1.IKeyValueSecretsEngineV1>();

        client.V1.Returns(v1);
        v1.Secrets.Returns(secrets);
        secrets.KeyValue.Returns(kv);
        kv.V1.Returns(kv1);

        var secret = new VaultSharp.V1.Commons.Secret<Dictionary<string, object>>
        {
            Data = new Dictionary<string, object>
            {
                ["conn-str"] = "Server=myhost;Database=db;"
            }
        };

        kv1.ReadSecretAsync("db/connection", "secret").Returns(Task.FromResult(secret));

        var config = new HashicorpVaultConfiguration
        {
            Token = "test-token",
            MountPath = "secret",
            EngineVersion = VaultEngineVersion.V1
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("DbConn", "vault/db/connection#conn-str");
        var result = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = reference });

        Assert.True(result.IsSuccess);
        Assert.Equal("Server=myhost;Database=db;", result.Value);
    }

    [Fact]
    public async Task ResolveSecretAsync_WithMockedVaultClient_TranslatesVaultApiNotFound()
    {
        var client = NSubstitute.Substitute.For<VaultSharp.IVaultClient>();
        var v1 = NSubstitute.Substitute.For<VaultSharp.V1.IVaultClientV1>();
        var secrets = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.ISecretsEngine>();
        var kv = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.IKeyValueSecretsEngine>();
        var kv2 = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.V2.IKeyValueSecretsEngineV2>();

        client.V1.Returns(v1);
        v1.Secrets.Returns(secrets);
        secrets.KeyValue.Returns(kv);
        kv.V2.Returns(kv2);

        kv2.ReadSecretAsync("missing/path", null, "secret")
            .Returns<Task<VaultSharp.V1.Commons.Secret<VaultSharp.V1.Commons.SecretData>>>(_ =>
                throw new VaultSharp.Core.VaultApiException(HttpStatusCode.NotFound, "Secret not found"));

        var config = new HashicorpVaultConfiguration
        {
            Token = "test-token",
            MountPath = "secret"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("MissingSec", "vault/missing/path");
        var result = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = reference });

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.NotFound, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretNotFound, result.Diagnostic.Code);
        Assert.DoesNotContain("Secret not found", result.Diagnostic.Message); // Verifies raw Vault message is not leaked
    }

    [Fact]
    public async Task ResolveSecretAsync_WithMockedVaultClient_TranslatesVaultApiForbidden()
    {
        var client = NSubstitute.Substitute.For<VaultSharp.IVaultClient>();
        var v1 = NSubstitute.Substitute.For<VaultSharp.V1.IVaultClientV1>();
        var secrets = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.ISecretsEngine>();
        var kv = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.IKeyValueSecretsEngine>();
        var kv2 = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.V2.IKeyValueSecretsEngineV2>();

        client.V1.Returns(v1);
        v1.Secrets.Returns(secrets);
        secrets.KeyValue.Returns(kv);
        kv.V2.Returns(kv2);

        kv2.ReadSecretAsync("forbidden/path", null, "secret")
            .Returns<Task<VaultSharp.V1.Commons.Secret<VaultSharp.V1.Commons.SecretData>>>(_ =>
                throw new VaultSharp.Core.VaultApiException(HttpStatusCode.Forbidden, "permission denied"));

        var config = new HashicorpVaultConfiguration
        {
            Token = "test-token",
            MountPath = "secret"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("ForbiddenSec", "vault/forbidden/path");
        var result = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = reference });

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.AuthenticationFailed, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretAuthenticationFailed, result.Diagnostic.Code);
        Assert.DoesNotContain("permission denied", result.Diagnostic.Message);
    }

    [Fact]
    public async Task ResolveSecretAsync_WithMockedVaultClient_TranslatesVaultApiServerError()
    {
        var client = NSubstitute.Substitute.For<VaultSharp.IVaultClient>();
        var v1 = NSubstitute.Substitute.For<VaultSharp.V1.IVaultClientV1>();
        var secrets = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.ISecretsEngine>();
        var kv = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.IKeyValueSecretsEngine>();
        var kv2 = NSubstitute.Substitute.For<VaultSharp.V1.SecretsEngines.KeyValue.V2.IKeyValueSecretsEngineV2>();

        client.V1.Returns(v1);
        v1.Secrets.Returns(secrets);
        secrets.KeyValue.Returns(kv);
        kv.V2.Returns(kv2);

        kv2.ReadSecretAsync("error/path", null, "secret")
            .Returns<Task<VaultSharp.V1.Commons.Secret<VaultSharp.V1.Commons.SecretData>>>(_ =>
                throw new VaultSharp.Core.VaultApiException(HttpStatusCode.InternalServerError, "internal error details"));

        var config = new HashicorpVaultConfiguration
        {
            Token = "test-token",
            MountPath = "secret"
        };

        using var provider = new HashicorpVaultSecretProvider(config, client);
        var reference = SecretReference.Parse("ErrorSec", "vault/error/path");
        var result = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = reference });

        Assert.False(result.IsSuccess);
        Assert.Equal(SecretResolutionStatus.ProviderError, result.Status);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(SecretDiagnosticCodes.SecretResolutionFailed, result.Diagnostic.Code);
        Assert.Contains("500", result.Diagnostic.Message);
        Assert.DoesNotContain("internal error details", result.Diagnostic.Message);
    }
}

internal sealed class MockHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _handler;

    public MockHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
    {
        _handler = handler;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return Task.FromResult(_handler(request, cancellationToken));
    }
}
