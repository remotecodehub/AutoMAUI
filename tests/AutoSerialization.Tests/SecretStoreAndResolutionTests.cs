using AutoCore;
using AutoPackages.Abstractions.Context;
using AutoSerialization.Context;
using AutoSerialization.Secrets;
using NSubstitute;
using Xunit;

namespace AutoSerialization.Tests;

public class SecretStoreAndResolutionTests
{
    [Fact]
    public async Task SecretStore_ResolvesDeclaredSecret_ViaProvider()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("ApiKey", "fake-vault/api/key");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, "my-secret-api-key"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "fake-vault/api/key", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var resolved = await store.ResolveSecretAsync("ApiKey");

        Assert.Equal("my-secret-api-key", resolved);
        Assert.True(store.IsResolved("ApiKey"));
        Assert.Empty(store.Diagnostics);

        // Verify provider was called once
        await provider.Received(1).ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SecretStore_CachesResolvedSecrets_InSingleRun()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("DbPassword", "fake-vault/db/pass");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, "secret-db-pass"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "DbPassword", Reference = "fake-vault/db/pass", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var first = await store.ResolveSecretAsync("DbPassword");
        var second = await store.ResolveSecretAsync("DbPassword");

        Assert.Equal("secret-db-pass", first);
        Assert.Equal("secret-db-pass", second);

        // Provider must only be called once; second call is served from in-memory cache
        await provider.Received(1).ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SecretStore_MissingRequiredSecret_EmitsDiagnostic_AndReturnsNull()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("MissingSecret", "fake-vault/missing");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.NotFound(reference, "fake-vault", "Secret not found."));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "MissingSecret", Reference = "fake-vault/missing", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var resolved = await store.ResolveSecretAsync("MissingSecret");

        Assert.Null(resolved);
        Assert.False(store.IsResolved("MissingSecret"));
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);
    }

    [Fact]
    public async Task SecretStore_MissingOptionalSecret_DoesNotEmitRequiredError()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("OptionalSecret", "fake-vault/opt", required: false);
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.NotFound(reference, "fake-vault", "Secret not found."));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "OptionalSecret", Reference = "fake-vault/opt", Required = false }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var resolved = await store.ResolveSecretAsync("OptionalSecret");

        Assert.Null(resolved);
        Assert.DoesNotContain(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);
    }

    [Fact]
    public async Task SecretStore_UndeclaredSecret_ProducesDiagnostic()
    {
        var registry = new SecretProviderRegistry();
        var store = new AutomationSecretStore(declarations: null, registry, allowUndeclaredSecrets: false);

        var resolved = await store.ResolveSecretAsync("UndeclaredApiKey");

        Assert.Null(resolved);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.SecretNotFound && d.Path == "UndeclaredApiKey");
    }

    [Fact]
    public async Task SecretStore_ProviderNotFound_EmitsDiagnostic()
    {
        var registry = new SecretProviderRegistry(); // Empty registry: no providers

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "vault/erp/api-key", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var resolved = await store.ResolveSecretAsync("ApiKey");

        Assert.Null(resolved);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.SecretProviderNotFound);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);
    }

    [Fact]
    public async Task SecretStore_ProviderThrowsException_HandlesGracefullyWithDiagnostic()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("failing-vault");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns<SecretResolutionResult>(_ => throw new HttpRequestException("Socket connection refused."));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "failing-vault/api/key", Required = true }
        };

        var store = new AutomationSecretStore(declarations, registry);

        var resolved = await store.ResolveSecretAsync("ApiKey");

        Assert.Null(resolved);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.SecretResolutionFailed);
        Assert.Contains(store.Diagnostics, d => d.Code == SecretDiagnosticCodes.RequiredSecretMissing);
    }

    [Fact]
    public async Task SecretStore_RespectsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var registry = new SecretProviderRegistry();
        var store = new AutomationSecretStore(declarations: null, registry);

        await Assert.ThrowsAsync<OperationCanceledException>(() => store.ResolveSecretAsync("AnySecret", cts.Token));
    }

    [Fact]
    public async Task SecretStore_RegistersResolvedSecretWithMasker()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("ApiKey", "fake-vault/api/key");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, "token-to-mask-12345"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var masker = new SecretMasker();
        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "fake-vault/api/key" }
        };

        var store = new AutomationSecretStore(declarations, registry, masker);

        await store.ResolveSecretAsync("ApiKey");

        Assert.True(masker.ContainsSecret("Logs containing token-to-mask-12345!"));
        Assert.Equal("Logs containing ***!", masker.Mask("Logs containing token-to-mask-12345!"));
    }

    [Fact]
    public async Task SecretStore_ClearCache_RemovesCachedValues()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("fake-vault");

        var reference = SecretReference.Parse("ApiKey", "fake-vault/api/key");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, "cached-val"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ApiKey", Reference = "fake-vault/api/key" }
        };

        var store = new AutomationSecretStore(declarations, registry);
        await store.ResolveSecretAsync("ApiKey");

        Assert.True(store.IsResolved("ApiKey"));

        store.ClearCache();

        Assert.False(store.IsResolved("ApiKey"));
    }

    [Fact]
    public async Task AutomationExecutionContext_IntegratesSecrets_EndToEnd()
    {
        var provider = Substitute.For<ISecretProvider>();
        provider.ProviderName.Returns("vault");
        var reference = SecretReference.Parse("ErpKey", "vault/erp/key");
        provider.ResolveSecretAsync(Arg.Any<SecretResolutionRequest>(), Arg.Any<CancellationToken>())
            .Returns(SecretResolutionResult.Success(reference, "live-erp-token"));

        var registry = new SecretProviderRegistry();
        registry.RegisterProvider(provider, isDefault: true);

        var declarations = new List<AutomationSecretDeclaration>
        {
            new() { Name = "ErpKey", Reference = "vault/erp/key" }
        };
        var secretStore = new AutomationSecretStore(declarations, registry);
        var variableStore = new AutomationVariableStore();

        using var tempDir = new TempDirectoryFixture();
        var context = new AutomationExecutionContext(tempDir.Path, variableStore, secretStore);

        // Resolve through IServiceExecutionContext
        var resolved = await context.Secrets.ResolveSecretAsync("ErpKey");

        Assert.Equal("live-erp-token", resolved);
        Assert.Equal("default", context.Metadata.AutomationId);
        Assert.NotNull(context.ResolveWorkspacePath("subdir/file.txt"));
    }
}

internal sealed class TempDirectoryFixture : IDisposable
{
    public string Path { get; }

    public TempDirectoryFixture()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AutoMAUI_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
        catch
        {
            // Suppress cleanup failures
        }
    }
}
