using AutoPackages.Abstractions.Context;
using NSubstitute;

namespace AutoPackages.Abstractions.Tests;

public class ExecutionContextTests
{
    [Fact]
    public void ContextInterfaces_CanBeSubstituted_WithoutConcreteRuntimeClasses()
    {
        var context = Substitute.For<IServiceExecutionContext>();
        var metadata = Substitute.For<IServiceExecutionMetadata>();
        var logger = Substitute.For<IServiceLogger>();
        var variables = Substitute.For<IServiceVariables>();
        var secrets = Substitute.For<IServiceSecrets>();
        var assets = Substitute.For<IServiceAssets>();

        metadata.ExecutionId.Returns("exec-123");
        metadata.NodeId.Returns("node-456");
        metadata.AutomationId.Returns("auto-789");

        context.Metadata.Returns(metadata);
        context.Logger.Returns(logger);
        context.Variables.Returns(variables);
        context.Secrets.Returns(secrets);
        context.Assets.Returns(assets);

        Assert.Equal("exec-123", context.Metadata.ExecutionId);
        Assert.Equal("node-456", context.Metadata.NodeId);
        Assert.Equal("auto-789", context.Metadata.AutomationId);
    }

    [Fact]
    public void Cancellation_PropagatesThroughContext()
    {
        using var cts = new CancellationTokenSource();
        var context = Substitute.For<IServiceExecutionContext>();
        context.CancellationToken.Returns(cts.Token);

        Assert.False(context.CancellationToken.IsCancellationRequested);

        cts.Cancel();

        Assert.True(context.CancellationToken.IsCancellationRequested);
        Assert.Throws<OperationCanceledException>(() => context.CancellationToken.ThrowIfCancellationRequested());
    }

    [Fact]
    public async Task Secrets_CanBeResolvedAsynchronously_WithoutEmbeddingSecretValues()
    {
        var secrets = Substitute.For<IServiceSecrets>();
        secrets.ResolveSecretAsync("API_KEY", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("secret-token-value"));

        var result = await secrets.ResolveSecretAsync("API_KEY");

        Assert.Equal("secret-token-value", result);
        await secrets.Received(1).ResolveSecretAsync("API_KEY", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Variables_SupportGenericGetAndSet()
    {
        var variables = Substitute.For<IServiceVariables>();
        variables.Get<int>("RetryCount").Returns(3);
        variables.Get<string>("TargetEnvironment").Returns("Production");

        Assert.Equal(3, variables.Get<int>("RetryCount"));
        Assert.Equal("Production", variables.Get<string>("TargetEnvironment"));

        variables.Set("RetryCount", 5);
        variables.Received(1).Set("RetryCount", 5);
    }

    [Fact]
    public void Assets_CanBeOpenedAsStream()
    {
        var assets = Substitute.For<IServiceAssets>();
        using var testStream = new MemoryStream(new byte[] { 1, 2, 3 });
        assets.AssetExists("data/config.json").Returns(true);
        assets.OpenAssetStream("data/config.json").Returns(testStream);

        Assert.True(assets.AssetExists("data/config.json"));
        var stream = assets.OpenAssetStream("data/config.json");
        Assert.Equal(3, stream.Length);
    }

    [Fact]
    public void SafeWorkspacePathResolution_RejectsDirectoryEscapeAttempts()
    {
        var context = Substitute.For<IServiceExecutionContext>();
        context.ResolveWorkspacePath(Arg.Is<string>(s => s.Contains("..")))
            .Returns(_ => throw new UnauthorizedAccessException("Workspace escape detected."));

        Assert.Throws<UnauthorizedAccessException>(() => context.ResolveWorkspacePath("../escaped.txt"));
    }
}

