using AutoMAUI.Client.Shared.Api.Clients;
using AutoMAUI.Client.Shared.Api.Configuration;
using AutoMAUI.Client.Shared.Services;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace AutoMAUI.Client.Shared.DependencyInjection;

/// <summary>
/// Provides dependency injection registration helpers for shared AutoMAUI client services and typed API clients.
/// </summary>
public static class ClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers MudBlazor, shared presentation state, navigation metadata, client options,
    /// and typed AutoMAUI Server HTTP API clients.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="configure">An optional delegate to customize <see cref="ClientAppOptions"/>.</param>
    /// <param name="configureApi">An optional delegate to customize <see cref="ServerApiOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddAutoMauiClientShared(
        this IServiceCollection services,
        Action<ClientAppOptions>? configure = null,
        Action<ServerApiOptions>? configureApi = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new ClientAppOptions();
        configure?.Invoke(options);

        var apiOptions = new ServerApiOptions();
        configureApi?.Invoke(apiOptions);

        services.AddSingleton(options);
        services.AddSingleton(apiOptions);
        services.AddSingleton<INavigationCatalog, NavigationCatalog>();
        services.AddScoped<IThemeStateService>(sp =>
            new ThemeStateService(sp.GetRequiredService<ClientAppOptions>().DefaultDarkMode));
        services.AddScoped<IServerConnectivityService, ServerConnectivityService>();
        services.AddSingleton<IInferenceReadinessService>(sp =>
            new InferenceReadinessService(
                sp.GetRequiredService<IInferenceApiClient>,
                sp.GetRequiredService<ServerApiOptions>()));

        services.AddHttpClient<IServerHealthApiClient, ServerHealthApiClient>(ConfigureServerHttpClient);
        services.AddHttpClient<IInferenceApiClient, InferenceApiClient>(ConfigureServerHttpClient);
        services.AddHttpClient<IWorkflowsApiClient, WorkflowsApiClient>(ConfigureServerHttpClient);
        services.AddHttpClient<IWorkflowExecutionsApiClient, WorkflowExecutionsApiClient>(ConfigureServerHttpClient);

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

    /// <summary>
    /// Applies shared base address and timeout defaults to typed AutoMAUI Server <see cref="HttpClient"/> instances.
    /// </summary>
    /// <param name="serviceProvider">The DI service provider.</param>
    /// <param name="httpClient">The <see cref="HttpClient"/> to configure.</param>
    private static void ConfigureServerHttpClient(IServiceProvider serviceProvider, HttpClient httpClient)
    {
        var apiOptions = serviceProvider.GetRequiredService<ServerApiOptions>();
        if (apiOptions.TryGetValidatedBaseUri(out var baseUri, out _))
        {
            httpClient.BaseAddress = baseUri;
        }

        // Per-request timeouts are enforced via linked CancellationTokenSource in ServerApiHttpExecutor.
        httpClient.Timeout = Timeout.InfiniteTimeSpan;
    }
}
