using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.DependencyInjection;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace AutoMAUI.Client.Shared.DependencyInjection;

/// <summary>
/// Provides dependency injection registration helpers for shared AutoMAUI Razor UI services
/// delegating all non-UI API and application services to <c>AutoMAUI.Client.Core</c>.
/// </summary>
public static class ClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers <c>AutoMAUI.Client.Core</c>, MudBlazor, shared presentation state, and navigation metadata.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configure">An optional delegate to customize <see cref="ClientAppOptions"/>.</param>
    /// <param name="configureApi">An optional delegate to customize <see cref="ServerApiOptions"/>.</param>
    /// <param name="hostKind">The active client host kind.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddAutoMauiClientShared(
        this IServiceCollection services,
        Action<ClientAppOptions>? configure = null,
        Action<ServerApiOptions>? configureApi = null,
        ClientHostKind hostKind = ClientHostKind.MauiDesktop)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new ClientAppOptions();
        configure?.Invoke(options);

        services.AddAutoMauiClientCore(hostKind, configureApi);
        services.AddSingleton(options);
        services.AddSingleton<INavigationCatalog, NavigationCatalog>();
        services.AddScoped<IThemeStateService>(sp =>
            new ThemeStateService(sp.GetRequiredService<ClientAppOptions>().DefaultDarkMode));

        services.AddMudServices(config =>
        {
            config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
            config.SnackbarConfiguration.PreventDuplicates = true;
            config.SnackbarConfiguration.NewestOnTop = true;
            config.SnackbarConfiguration.HideTransitionDuration = 150;
            config.SnackbarConfiguration.ShowTransitionDuration = 150;
            config.SnackbarConfiguration.VisibleStateDuration = 3500;
            config.SnackbarConfiguration.ShowCloseIcon = true;
        });

        return services;
    }
}
