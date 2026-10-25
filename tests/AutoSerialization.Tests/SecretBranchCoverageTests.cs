using System.Net;
using System.Text;
using AutoCore;
using AutoPackages.Abstractions.Context;
using AutoSerialization.Context;
using AutoSerialization.Secrets;
using AutoSerialization.Secrets.Providers.HashicorpVault;
using NSubstitute;
using Xunit;

namespace AutoSerialization.Tests;

/// <summary>
/// Dedicated branch coverage tests for the Secret subsystem (Issue #5)
/// targeting 100% branch, line, and method coverage across all secret and context classes.
/// </summary>
public class SecretBranchCoverageTests
{
    [Fact]
    public void AutomationExecutionContext_ConstructorAndProperties_CoverAllBranches()
    {
        Assert.Throws<ArgumentException>(() => new AutomationExecutionContext("", Substitute.For<IServiceVariables>(), Substitute.For<IServiceSecrets>()));
        Assert.Throws<ArgumentNullException>(() => new AutomationExecutionContext("C:\\temp", null!, Substitute.For<IServiceSecrets>()));
        Assert.Throws<ArgumentNullException>(() => new AutomationExecutionContext("C:\\temp", Substitute.For<IServiceVariables>(), null!));

        using var tempDir = new TempDirectoryFixture();
        var varStore = new AutomationVariableStore();
        var secretStore = new AutomationSecretStore(null, new SecretProviderRegistry());

        // Default metadata, logger, assets
        var context = new AutomationExecutionContext(tempDir.Path, varStore, secretStore);

        Assert.NotNull(context.Metadata);
        Assert.NotNull(context.Logger);
        Assert.NotNull(context.Assets);
        Assert.NotNull(context.Variables);
        Assert.NotNull(context.Secrets);
        Assert.False(context.CancellationToken.IsCancellationRequested);

        // Exercise SimpleExecutionMetadata
        var meta = new SimpleExecutionMetadata
        {
            ExecutionId = "exec-1",
            NodeId = "node-1",
            AutomationId = "auto-1",
            Properties = new Dictionary<string, string> { ["env"] = "test" }
        };
        Assert.Equal("exec-1", meta.ExecutionId);
        Assert.Equal("node-1", meta.NodeId);
        Assert.Equal("auto-1", meta.AutomationId);
        Assert.Single(meta.Properties);

        // Exercise NullServiceLogger
        var nullLogger = NullServiceLogger.Instance;
        nullLogger.LogDebug("debug");
        nullLogger.LogInfo("info");
        nullLogger.LogWarning("warn");
        nullLogger.LogError("error", new Exception());

        // Exercise NullServiceAssets
        var nullAssets = NullServiceAssets.Instance;
        Assert.False(nullAssets.AssetExists("file.txt"));
        Assert.Throws<FileNotFoundException>(() => nullAssets.OpenAssetStream("file.txt"));

        // Exercise ResolveWorkspacePath validation branches
        Assert.Throws<ArgumentException>(() => context.ResolveWorkspacePath(""));
        Assert.Throws<ArgumentException>(() => context.ResolveWorkspacePath("   "));
        Assert.Throws<UnauthorizedAccessException>(() => context.ResolveWorkspacePath("../escaped.txt"));
        Assert.Throws<UnauthorizedAccessException>(() => context.ResolveWorkspacePath("sub/../../escaped.txt"));
        Assert.NotNull(context.ResolveWorkspacePath("safe/path.txt"));
    }

    [Fact]
    public void AutomationSecretValidator_CoversAllBranches()
    {
        var validator = new AutomationSecretValidator();

        // Null list
        var resNull = validator.Validate(null);
        Assert.True(resNull.IsValid);

        // Valid secrets
        var secrets = new List<AutomationSecretDeclaration>
        {
            new() { Name = "Valid_Secret_1", Reference = "vault/valid/path" },
            new() { Name = "Valid_Secret_2", Reference = null }
        };
        var resValid = validator.Validate(secrets);
        Assert.True(resValid.IsValid);

        // Empty / whitespace name
        var resEmpty = validator.Validate(new[] { new AutomationSecretDeclaration { Name = "  " } });
        Assert.False(resEmpty.IsValid);

        // IsDisallowedSecretPropertyName branches
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName(null!));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName(""));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("   "));
        Assert.False(AutomationSecretValidator.IsDisallowedSecretPropertyName("safeName"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("value"));
        Assert.True(AutomationSecretValidator.IsDisallowedSecretPropertyName("  password  "));
    }

    [Fact]
    public void SecretProviderRegistry_CoversAllBranches()
    {
        var registry = new SecretProviderRegistry();
        Assert.Null(registry.DefaultProvider);
        Assert.Empty(registry.RegisteredProviders);

        var p1 = Substitute.For<ISecretProvider>();
        p1.ProviderName.Returns("p1");

        var p2 = Substitute.For<ISecretProvider>();
        p2.ProviderName.Returns("p2");

        // First provider becomes default automatically
        registry.RegisterProvider(p1);
        Assert.Equal(p1, registry.DefaultProvider);

        // Second provider registered as explicit default
        registry.RegisterProvider(p2, isDefault: true);
        Assert.Equal(p2, registry.DefaultProvider);
        Assert.Equal(2, registry.RegisteredProviders.Count);

        // GetProvider branches
        Assert.Equal(p2, registry.GetProvider(null));
        Assert.Equal(p2, registry.GetProvider(""));
        Assert.Equal(p2, registry.GetProvider("   "));
        Assert.Equal(p1, registry.GetProvider("p1"));
        Assert.Equal(p1, registry.GetProvider("P1"));
        Assert.Equal(p2, registry.GetProvider("p2"));
        Assert.Null(registry.GetProvider("non-existent"));

        Assert.Throws<ArgumentNullException>(() => registry.RegisterProvider(null!));
    }

    [Fact]
    public void SecretMasker_CoversAllBranches()
    {
        var masker = new SecretMasker();

        // Null / empty mask
        Assert.Equal(string.Empty, masker.Mask(null));
        Assert.Equal(string.Empty, masker.Mask(""));
        Assert.False(masker.ContainsSecret(null));
        Assert.False(masker.ContainsSecret(""));

        // No registered secrets
        Assert.Equal("plain text", masker.Mask("plain text"));
        Assert.False(masker.ContainsSecret("plain text"));

        // Duplicate registration
        masker.RegisterSecret("my-token");
        masker.RegisterSecret("my-token"); // duplicate: returns false internally

        Assert.True(masker.ContainsSecret("Here is my-token"));
        Assert.Equal("Here is ***", masker.Mask("Here is my-token"));
    }

    [Fact]
    public void SecretReference_CoversAllBranches()
    {
        // Null / whitespace reference returns LogicalName as Path
        Assert.True(SecretReference.IsValidReference(null));
        Assert.True(SecretReference.IsValidReference(""));
        Assert.True(SecretReference.IsValidReference("  "));

        // FromDeclaration null check
        Assert.Throws<ArgumentNullException>(() => SecretReference.FromDeclaration(null!));

        // Scheme format without fragment
        var refSchemeNoHash = SecretReference.Parse("Sec", "vault://my/secret/path");
        Assert.Equal("vault", refSchemeNoHash.ProviderHint);
        Assert.Equal("my/secret/path", refSchemeNoHash.Path);
        Assert.Null(refSchemeNoHash.Key);

        // Fragment format without vault prefix
        var refPlainFrag = SecretReference.Parse("Sec", "custom/path#field");
        Assert.Null(refPlainFrag.ProviderHint);
        Assert.Equal("custom/path", refPlainFrag.Path);
        Assert.Equal("field", refPlainFrag.Key);

        // Slash format with vault/ prefix
        var refVaultPrefix = SecretReference.Parse("Sec", "vault/singlepath");
        Assert.Equal("vault", refVaultPrefix.ProviderHint);
        Assert.Equal("singlepath", refVaultPrefix.Path);
        Assert.Null(refVaultPrefix.Key);

        // Plain reference without slash or scheme
        var refPlain = SecretReference.Parse("Sec", "simplepath");
        Assert.Null(refPlain.ProviderHint);
        Assert.Equal("simplepath", refPlain.Path);
        Assert.Null(refPlain.Key);
    }

    [Fact]
    public async Task AutomationSecretStore_CoversAllBranches()
    {
        var registry = new SecretProviderRegistry();
        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "Sec1", Reference = "vault/path1", Required = false },
            new() { Name = "Sec2", Reference = "vault/path2", Required = true },
            new() { Name = "BadRef", Reference = "vault/path/../escaped", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry, allowUndeclaredSecrets: true);

        // Declarations and Masker properties
        Assert.Equal(3, store.Declarations.Count);
        Assert.NotNull(store.Masker);

        // Resolve null or whitespace
        Assert.Null(await store.ResolveSecretAsync(""));
        Assert.Null(await store.ResolveSecretAsync("   "));

        // IsResolved null or whitespace
        Assert.False(store.IsResolved(""));
        Assert.False(store.IsResolved("   "));

        // Malformed reference in declaration
        Assert.Null(await store.ResolveSecretAsync("BadRef"));
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.InvalidSecretReference);

        // Optional secret when provider is missing
        Assert.Null(await store.ResolveSecretAsync("Sec1"));
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.SecretProviderNotFound);

        // Required secret when provider is missing
        Assert.Null(await store.ResolveSecretAsync("Sec2"));
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);

        // Undeclared secret when allowUndeclaredSecrets is true (treated as optional)
        Assert.Null(await store.ResolveSecretAsync("AdHocSecret"));

        // Provider error on optional secret (should not add RequiredSecretMissing)
        var failingProvider = Substitute.For<ISecretProvider>();
        failingProvider.ProviderName.Returns("vault");
        failingProvider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns<SecretResolutionResult>(_ => throw new InvalidOperationException("Fail"));

        registry.RegisterProvider(failingProvider, isDefault: true);
        var resOptionalFail = await store.ResolveSecretAsync("Sec1");
        Assert.Null(resOptionalFail);

        // Provider returns error diagnostic for required secret
        failingProvider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.ProviderError(SecretReference.Parse("Sec2", "vault/path2"), "vault", "General error."));

        var resReqFail = await store.ResolveSecretAsync("Sec2");
        Assert.Null(resReqFail);

        // Provider returns error diagnostic for optional secret
        failingProvider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.ProviderError(SecretReference.Parse("Sec1", "vault/path1"), "vault", "General error."));

        var resOptFail2 = await store.ResolveSecretAsync("Sec1");
        Assert.Null(resOptFail2);
    }

    [Fact]
    public async Task HashicorpVaultSecretProvider_CoversAllBranches()
    {
        // Missing path
        var config = new HashicorpVaultConfiguration
        {
            Token = "token-xyz",
            Namespace = "corp-namespace",
            MountPath = "secret"
        };

        var handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);
        using var provider = new HashicorpVaultSecretProvider(config, client);

        Assert.Equal("vault", provider.ProviderName);
        Assert.NotNull(provider.Configuration);

        var emptyPathRef = new SecretReference("EmptyPath", "");
        var resEmptyPath = await provider.ResolveSecretAsync(new SecretResolutionRequest { Reference = emptyPathRef });
        Assert.Equal(SecretResolutionStatus.InvalidReference, resEmptyPath.Status);

        // Empty data dictionary
        var emptyDataHandler = new MockHttpMessageHandler((req, ct) =>
        {
            Assert.Equal("corp-namespace", req.Headers.GetValues("X-Vault-Namespace").First());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data": {"data": {}}}""", Encoding.UTF8, "application/json")
            };
        });
        using var clientEmpty = new HttpClient(emptyDataHandler);
        using var providerEmpty = new HashicorpVaultSecretProvider(config, clientEmpty);

        var resEmpty = await providerEmpty.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Sec", "vault/empty") });
        Assert.Equal(SecretResolutionStatus.NotFound, resEmpty.Status);

        // Key named "value" in data
        var valueDataHandler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data": {"data": {"value": "val-123", "extra": "foo"}}}""", Encoding.UTF8, "application/json")
        });
        using var clientValue = new HttpClient(valueDataHandler);
        using var providerValue = new HashicorpVaultSecretProvider(config, clientValue);

        var resValue = await providerValue.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Sec", "vault/val") });
        Assert.Equal("val-123", resValue.Value);

        // Key named after logical name in data
        var namedDataHandler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data": {"data": {"MyKey": "named-val", "extra": "foo"}}}""", Encoding.UTF8, "application/json")
        });
        using var clientNamed = new HttpClient(namedDataHandler);
        using var providerNamed = new HashicorpVaultSecretProvider(config, clientNamed);

        var resNamed = await providerNamed.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("MyKey", "vault/named") });
        Assert.Equal("named-val", resNamed.Value);

        // Key not found when explicit key was requested
        var explicitKeyNotFoundHandler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data": {"data": {"otherKey": "foo"}}}""", Encoding.UTF8, "application/json")
        });
        using var clientExpNotFound = new HttpClient(explicitKeyNotFoundHandler);
        using var providerExpNotFound = new HashicorpVaultSecretProvider(config, clientExpNotFound);

        var resExpNotFound = await providerExpNotFound.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/path#missingKey") });
        Assert.Equal(SecretResolutionStatus.NotFound, resExpNotFound.Status);

        // Malformed KV v2 JSON response structure
        var malformedV2Handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"unexpected": "json"}""", Encoding.UTF8, "application/json")
        });
        using var clientMalformedV2 = new HttpClient(malformedV2Handler);
        using var providerMalformedV2 = new HashicorpVaultSecretProvider(config, clientMalformedV2);

        var resMalformedV2 = await providerMalformedV2.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/path") });
        Assert.Equal(SecretResolutionStatus.ProviderError, resMalformedV2.Status);

        // Malformed KV v1 JSON response structure
        var configV1 = config with { EngineVersion = VaultEngineVersion.V1 };
        var malformedV1Handler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"unexpected": "json"}""", Encoding.UTF8, "application/json")
        });
        using var clientMalformedV1 = new HttpClient(malformedV1Handler);
        using var providerMalformedV1 = new HashicorpVaultSecretProvider(configV1, clientMalformedV1);

        var resMalformedV1 = await providerMalformedV1.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/path") });
        Assert.Equal(SecretResolutionStatus.ProviderError, resMalformedV1.Status);

        // KV data contains non-string JSON value (parsed as raw text)
        var rawJsonDataHandler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"data": {"data": {"numberVal": 12345}}}""", Encoding.UTF8, "application/json")
        });
        using var clientRaw = new HttpClient(rawJsonDataHandler);
        using var providerRaw = new HashicorpVaultSecretProvider(config, clientRaw);

        var resRaw = await providerRaw.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/path") });
        Assert.Equal("12345", resRaw.Value);

        // HTTP status codes other than 404/403 (e.g. 500, 503)
        var serverErrorHandler = new MockHttpMessageHandler((req, ct) => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        using var client500 = new HttpClient(serverErrorHandler);
        using var provider500 = new HashicorpVaultSecretProvider(config, client500);

        var res500 = await provider500.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/path") });
        Assert.Equal(SecretResolutionStatus.ProviderError, res500.Status);

        // Path normalization with redundant mount path and data/ prefix
        var pathNormHandler = new MockHttpMessageHandler((req, ct) =>
        {
            Assert.Equal("/v1/secret/data/my/subpath", req.RequestUri?.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data": {"data": {"k": "v"}}}""", Encoding.UTF8, "application/json")
            };
        });
        using var clientNorm = new HttpClient(pathNormHandler);
        using var providerNorm = new HashicorpVaultSecretProvider(config, clientNorm);

        var resNorm1 = await providerNorm.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/secret/my/subpath") });
        Assert.Equal("v", resNorm1.Value);

        var resNorm2 = await providerNorm.ResolveSecretAsync(new SecretResolutionRequest { Reference = SecretReference.Parse("Key", "vault/data/my/subpath") });
        Assert.Equal("v", resNorm2.Value);

        // Default constructor and Dispose
        var configDefault = new HashicorpVaultConfiguration
        {
            ServerUrl = new Uri("http://localhost:8200"),
            Token = "tok",
            SkipTlsVerification = true
        };
        using var defaultProvider = new HashicorpVaultSecretProvider(configDefault);
        Assert.NotNull(defaultProvider);
    }

    [Fact]
    public void HashicorpVaultConfiguration_FromEnvironment_CoversAllVariableBranches()
    {
        // VAULT_SKIP_VERIFY="1", VAULT_ENGINE_VERSION="1"
        var env1 = new DictionaryEnvironmentVariableProvider(new Dictionary<string, string?>
        {
            ["VAULT_ADDR"] = "https://vault.domain.com:8200",
            ["VAULT_TOKEN"] = "token-1",
            ["VAULT_SKIP_VERIFY"] = "1",
            ["VAULT_ENGINE_VERSION"] = "1"
        });
        var config1 = HashicorpVaultConfiguration.FromEnvironment(env1);
        Assert.True(config1.SkipTlsVerification);
        Assert.Equal(VaultEngineVersion.V1, config1.EngineVersion);

        // VAULT_ADDR invalid URI fallback to default
        var envInvalid = new DictionaryEnvironmentVariableProvider(new Dictionary<string, string?>
        {
            ["VAULT_ADDR"] = "not-a-valid-uri"
        });
        var configInvalid = HashicorpVaultConfiguration.FromEnvironment(envInvalid);
        Assert.Equal(HashicorpVaultConfiguration.DefaultServerUrl, configInvalid.ServerUrl);

        // Empty environment
        var envEmpty = new NullEnvironmentVariableProvider();
        var configEmpty = HashicorpVaultConfiguration.FromEnvironment(envEmpty);
        Assert.Equal(HashicorpVaultConfiguration.DefaultServerUrl, configEmpty.ServerUrl);
        Assert.Null(configEmpty.Token);
        Assert.Equal("secret", configEmpty.MountPath);
        Assert.False(configEmpty.SkipTlsVerification);
        Assert.Equal(VaultEngineVersion.V2, configEmpty.EngineVersion);
    }
}

