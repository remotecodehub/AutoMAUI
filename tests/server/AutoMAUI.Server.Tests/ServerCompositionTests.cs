using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Composition;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies centralized dependency injection registration in <see cref="ServerCompositionExtensions"/>.
/// </summary>
public sealed class ServerCompositionTests
{
    /// <summary>
    /// Ensures <see cref="ServerCompositionExtensions.AddAutoMauiServer"/> registers expected services and defaults.
    /// </summary>
    [Fact]
    public void AddAutoMauiServer_RegistersTimeProviderAndDefaultOptions()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        services.AddAutoMauiServer(configuration);

        using var provider = services.BuildServiceProvider();

        var timeProvider = provider.GetRequiredService<TimeProvider>();
        var options = provider.GetRequiredService<IOptions<ServerOptions>>().Value;

        Assert.Same(TimeProvider.System, timeProvider);
        Assert.Equal("AutoMAUI.Server", options.ServiceName);
        Assert.Equal(30, options.ShutdownTimeoutSeconds);
        Assert.False(options.EnableHttpsRedirection);
    }

    /// <summary>
    /// Ensures <see cref="ServerOptions"/> binds values from configuration.
    /// </summary>
    [Fact]
    public void AddAutoMauiServer_BindsConfiguredServerOptions()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Server:ServiceName"] = "AutoMAUI.Custom",
                ["Server:ShutdownTimeoutSeconds"] = "45",
                ["Server:EnableHttpsRedirection"] = "true"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddAutoMauiServer(configuration);

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<ServerOptions>>().Value;

        Assert.Equal("AutoMAUI.Custom", options.ServiceName);
        Assert.Equal(45, options.ShutdownTimeoutSeconds);
        Assert.True(options.EnableHttpsRedirection);
    }

    /// <summary>
    /// Ensures invalid <see cref="ServerOptions"/> values trigger options validation failure.
    /// </summary>
    [Fact]
    public void AddAutoMauiServer_WithInvalidOptions_FailsValidation()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Server:ServiceName"] = "",
                ["Server:ShutdownTimeoutSeconds"] = "0"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddAutoMauiServer(configuration);

        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<ServerOptions>>().Value);
    }

    /// <summary>
    /// Ensures <see cref="ServerCompositionExtensions.AddAutoMauiServer"/> rejects null arguments.
    /// </summary>
    [Fact]
    public void AddAutoMauiServer_WithNullArguments_ThrowsArgumentNullException()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => ServerCompositionExtensions.AddAutoMauiServer(null!, configuration));
        Assert.Throws<ArgumentNullException>(() => services.AddAutoMauiServer(null!));
    }
}
