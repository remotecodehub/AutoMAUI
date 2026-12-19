using AutoMAUI.Client.Shared.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace AutoMAUI.Client.Shared.DependencyInjection;

/// <summary>
/// Provides dependency injection registration helpers for shared AutoMAUI client services.
/// </summary>
public static class ClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers MudBlazor, shared presentation state, navigation metadata, and client options.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configure">An optional delegate to customize <see cref="ClientAppOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddAutoMauiClientShared(
        this IServiceCollection services,
        Action<ClientAppOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new ClientAppOptions();
        configure?.Invoke(options);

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
