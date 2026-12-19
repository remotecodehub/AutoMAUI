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
    /// Verifies that default options and required shared and MudBlazor services are registered.
    /// </summary>
    [Fact]
    public void AddAutoMauiClientShared_RegistersExpectedServicesAndDefaultOptions()
    {
        var services = new ServiceCollection();
        services.AddAutoMauiClientShared();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<ClientAppOptions>();
        var navigationCatalog = provider.GetRequiredService<INavigationCatalog>();
        var themeState = scope.ServiceProvider.GetRequiredService<IThemeStateService>();

        Assert.Equal("AutoMAUI", options.ApplicationName);
        Assert.Equal("Client", options.HostName);
        Assert.False(options.DefaultDarkMode);
        Assert.NotEmpty(navigationCatalog.PrimaryItems);
        Assert.False(themeState.IsDarkMode);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(ISnackbar));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IDialogService));
    }

    /// <summary>
    /// Verifies that caller-supplied configuration customizes <see cref="ClientAppOptions"/> and initial theme state.
    /// </summary>
    [Fact]
    public void AddAutoMauiClientShared_AppliesCustomConfiguration()
    {
        var services = new ServiceCollection();
        services.AddAutoMauiClientShared(options =>
        {
            options.HostName = "WebAssembly";
            options.DefaultDarkMode = true;
        });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<ClientAppOptions>();
        var themeState = scope.ServiceProvider.GetRequiredService<IThemeStateService>();

        Assert.Equal("WebAssembly", options.HostName);
        Assert.True(options.DefaultDarkMode);
        Assert.True(themeState.IsDarkMode);
    }
}
