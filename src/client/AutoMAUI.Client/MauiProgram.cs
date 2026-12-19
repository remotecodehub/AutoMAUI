using AutoMAUI.Client.Configuration;
using AutoMAUI.Client.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Services;
using Microsoft.Extensions.Logging;
#if DEBUG
using Microsoft.Maui.DevFlow.Agent;
using Microsoft.Maui.DevFlow.Blazor;
#endif

namespace AutoMAUI.Client;

/// <summary>
/// Configures and builds the .NET MAUI Blazor Hybrid host application.
/// </summary>
public static class MauiProgram
{
    /// <summary>
    /// Creates and configures the <see cref="MauiApp"/> instance with shared Blazor UI,
    /// platform services, and environment-specific AutoMAUI Server API configuration.
    /// </summary>
    /// <returns>The configured <see cref="MauiApp"/>.</returns>
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        var serverApiOptions = MauiServerApiConfigurationLoader.Load();

        builder.Services.AddSingleton<IFormFactor, FormFactor>();
        builder.Services.AddSingleton<IAppDataStorageService, MauiAppDataStorageService>();
        builder.Services.AddAutoMauiClientShared(
            configure: options =>
            {
                options.HostName = "MAUI Hybrid";
            },
            configureApi: apiOptions =>
            {
                apiOptions.BaseAddress = serverApiOptions.BaseAddress;
                apiOptions.RequestTimeoutSeconds = serverApiOptions.RequestTimeoutSeconds;
                apiOptions.HealthCheckTimeoutSeconds = serverApiOptions.HealthCheckTimeoutSeconds;
            });

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
        builder.AddMauiDevFlowAgent();
        builder.AddMauiBlazorDevFlowTools();
#endif

        return builder.Build();
    }
}
