using AutoMAUI.Client.Configuration;
using AutoMAUI.Client.Core.Services;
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
    /// Creates and configures the <see cref="MauiApp"/> instance with shared Core services,
    /// MudBlazor UI, native storage adapters, and environment-specific AutoMAUI Server API configuration.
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
        var hostKind = ResolveHostKind();

        builder.Services.AddSingleton<IFormFactor, FormFactor>();
        builder.Services.AddSingleton<ISecretStore, MauiSecureSecretStore>();
        builder.Services.AddSingleton<ISecretPreferences, MauiSecretPreferences>();
        builder.Services.AddSingleton<ISetupProgressStore, MauiPreferencesSetupProgressStore>();
        builder.Services.AddAutoMauiClientShared(
            configure: options =>
            {
                options.HostName = hostKind == ClientHostKind.MauiDesktop ? "MAUI Desktop" : "MAUI Mobile";
            },
            configureApi: apiOptions =>
            {
                apiOptions.BaseAddress = serverApiOptions.BaseAddress;
                apiOptions.RequestTimeoutSeconds = serverApiOptions.RequestTimeoutSeconds;
                apiOptions.HealthCheckTimeoutSeconds = serverApiOptions.HealthCheckTimeoutSeconds;
            },
            hostKind: hostKind);

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
        builder.AddMauiDevFlowAgent();
        builder.AddMauiBlazorDevFlowTools();
#endif

        return builder.Build();
    }

    /// <summary>
    /// Determines whether this MAUI host is running on a supported desktop platform or a mobile platform.
    /// </summary>
    /// <returns><see cref="ClientHostKind.MauiDesktop"/> on Windows/MacCatalyst; otherwise <see cref="ClientHostKind.MauiMobile"/>.</returns>
    private static ClientHostKind ResolveHostKind()
    {
#if WINDOWS || MACCATALYST
        return ClientHostKind.MauiDesktop;
#else
        return ClientHostKind.MauiMobile;
#endif
    }
}
