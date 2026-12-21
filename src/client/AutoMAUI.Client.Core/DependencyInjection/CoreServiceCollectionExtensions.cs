using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AutoMAUI.Client.Core.DependencyInjection;

/// <summary>
/// Provides host-independent dependency injection registration for <c>AutoMAUI.Client.Core</c>.
/// Consumed identically by MAUI, Shared Razor UI / WebAssembly, and the CLI host.
/// </summary>
public static class CoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers shared server API options, typed HTTP clients, connectivity, inference readiness,
    /// setup progress, host capabilities, and bridge client abstractions.
    /// </summary>
    /// <param name="services">The target service collection.</param>
    /// <param name="hostKind">The active host kind.</param>
    /// <param name="configureApi">Optional delegate to customize <see cref="ServerApiOptions"/>.</param>
    /// <returns>The updated <see cref="IServiceCollection"/> for chaining.</returns>
    public static IServiceCollection AddAutoMauiClientCore(
        this IServiceCollection services,
        ClientHostKind hostKind = ClientHostKind.MauiDesktop,
        Action<ServerApiOptions>? configureApi = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var apiOptions = new ServerApiOptions();
        configureApi?.Invoke(apiOptions);

        services.AddSingleton(apiOptions);
        services.TryAddSingleton<IClientHostCapabilities>(new DefaultClientHostCapabilities(hostKind));
        services.TryAddSingleton<IClientPackageDiscovery, NoClientPackageDiscovery>();
        services.TryAddSingleton<ISecretStore>(new InMemorySecretStore(isSupported: false));
        services.TryAddSingleton<ISecretPreferences>(sp => new SecretPreferencesBase(
            sp.GetRequiredService<ISecretStore>(),
            sp.GetRequiredService<ISecretsApiClient>()));
        services.TryAddSingleton<IAuthSessionService, AuthSessionService>();
        services.TryAddSingleton<IAuthUiCoordinator>(sp =>
            new AuthUiCoordinator(
                sp.GetRequiredService<IAuthSessionService>(),
                sp.GetRequiredService<IAuthApiClient>));
        services.TryAddSingleton<ISetupProgressStore, InMemorySetupProgressStore>();
        services.AddSingleton<ISetupSectionExtension, PackageSetupExtensionPlaceholder>();
        services.AddTransient<AuthenticatedServerHttpHandler>();

        services.AddScoped<IServerConnectivityService, ServerConnectivityService>();
        services.AddSingleton<IInferenceReadinessService>(sp =>
            new InferenceReadinessService(
                sp.GetRequiredService<IInferenceApiClient>,
                sp.GetRequiredService<ServerApiOptions>()));

        services.AddHttpClient<IServerHealthApiClient, ServerHealthApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IAuthApiClient, AuthApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<ISetupApiClient, SetupApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IApiKeysApiClient, ApiKeysApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IProviderProfilesApiClient, ProviderProfilesApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<ISecretsApiClient, SecretsApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IModelsApiClient, ModelsApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IInferenceApiClient, InferenceApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<ISelfHostedInferenceApiClient, SelfHostedInferenceApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IWorkflowsApiClient, WorkflowsApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IWorkflowAuthoringApiClient, WorkflowAuthoringApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IManifestsApiClient, ManifestsApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IWorkflowExecutionsApiClient, WorkflowExecutionsApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IProvisioningApiClient, ProvisioningApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IAdminApiClient, AdminApiClient>(ConfigureServerHttpClient)
            .AddHttpMessageHandler<AuthenticatedServerHttpHandler>();
        services.AddHttpClient<IBridgeClient, HttpBridgeClient>();
        services.AddHttpClient<IPublicManifestService, PublicManifestService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        return services;
    }

    /// <summary>
    /// Applies shared base address and infinite client timeout defaults to typed AutoMAUI Server <see cref="HttpClient"/> instances.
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

        httpClient.Timeout = Timeout.InfiniteTimeSpan;
    }
}
