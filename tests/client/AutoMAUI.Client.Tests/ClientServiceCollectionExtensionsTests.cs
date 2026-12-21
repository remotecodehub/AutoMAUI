using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies dependency injection composition for <see cref="ClientServiceCollectionExtensions"/>.
/// </summary>
public sealed class ClientServiceCollectionExtensionsTests
{
    /// <summary>
    /// Verifies that default options, shared services, MudBlazor services, and typed API clients are registered.
    /// </summary>
    [Fact]
    public void AddAutoMauiClientShared_RegistersExpectedServicesAndDefaultOptions()
    {
        var services = new ServiceCollection();
        services.AddAutoMauiClientShared();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<ClientAppOptions>();
        var apiOptions = provider.GetRequiredService<ServerApiOptions>();
        var navigationCatalog = provider.GetRequiredService<INavigationCatalog>();
        var themeState = scope.ServiceProvider.GetRequiredService<IThemeStateService>();
        var healthClient = scope.ServiceProvider.GetRequiredService<IServerHealthApiClient>();
        var inferenceClient = scope.ServiceProvider.GetRequiredService<IInferenceApiClient>();
        var workflowsClient = scope.ServiceProvider.GetRequiredService<IWorkflowsApiClient>();
        var executionsClient = scope.ServiceProvider.GetRequiredService<IWorkflowExecutionsApiClient>();
        var connectivityService = scope.ServiceProvider.GetRequiredService<IServerConnectivityService>();
        var inferenceReadiness1 = provider.GetRequiredService<IInferenceReadinessService>();
        var inferenceReadiness2 = scope.ServiceProvider.GetRequiredService<IInferenceReadinessService>();

        Assert.Equal("AutoMAUI", options.ApplicationName);
        Assert.Equal("Client", options.HostName);
        Assert.False(options.DefaultDarkMode);
        Assert.Null(apiOptions.BaseAddress);
        Assert.NotEmpty(navigationCatalog.PrimaryItems);
        Assert.False(themeState.IsDarkMode);
        Assert.NotNull(healthClient);
        Assert.NotNull(inferenceClient);
        Assert.NotNull(workflowsClient);
        Assert.NotNull(executionsClient);
        Assert.NotNull(connectivityService);
        Assert.Same(inferenceReadiness1, inferenceReadiness2);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ISnackbar));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IDialogService));
    }

    /// <summary>
    /// Verifies that caller-supplied configuration customizes <see cref="ClientAppOptions"/> and <see cref="ServerApiOptions"/>.
    /// </summary>
    [Fact]
    public void AddAutoMauiClientShared_AppliesCustomConfiguration()
    {
        var services = new ServiceCollection();
        services.AddAutoMauiClientShared(
            configure: options =>
            {
                options.HostName = "WebAssembly";
                options.DefaultDarkMode = true;
            },
            configureApi: apiOptions =>
            {
                apiOptions.BaseAddress = "https://api.automaui.test";
                apiOptions.RequestTimeoutSeconds = 30;
                apiOptions.HealthCheckTimeoutSeconds = 8;
            });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<ClientAppOptions>();
        var apiOptions = provider.GetRequiredService<ServerApiOptions>();
        var themeState = scope.ServiceProvider.GetRequiredService<IThemeStateService>();

        Assert.Equal("WebAssembly", options.HostName);
        Assert.True(options.DefaultDarkMode);
        Assert.True(themeState.IsDarkMode);
        Assert.Equal("https://api.automaui.test", apiOptions.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(30), apiOptions.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(ServerApiOptions.MinTimeoutSeconds), apiOptions.HealthCheckTimeout);
    }
}
