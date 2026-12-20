using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Infrastructure.Inference.SelfHosted;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Registers optional GGUF inference providers, self-hosted OpenAI-compatible inference support,
/// dynamic active provider routing, HTTP client configuration, and lifecycle services.
/// </summary>
public static class InfrastructureInferenceExtensions
{
    /// <summary>
    /// Registers the configured <see cref="IInferenceProvider"/> (wrapped in <see cref="DynamicInferenceProviderRouter"/>),
    /// <see cref="IInferenceService"/>, self-hosted profile services, and startup validation.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiInference(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IValidateOptions<InferenceOptions>, InferenceOptionsValidator>();

        services.AddHttpClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static serviceProvider =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<InferenceOptions>>().Value;
                return new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseCookies = false,
                    ConnectTimeout = TimeSpan.FromSeconds(Math.Clamp(options.ConnectionTimeoutSeconds, 1, 120))
                };
            });

        services.AddSingleton<ISelfHostedEndpointValidator, SsrfSafeSelfHostedEndpointValidator>();
        services.AddScoped<ISelfHostedProfileRepository, EfSelfHostedProfileRepository>();
        services.AddScoped<ISelfHostedInferenceService, SelfHostedInferenceService>();
        services.AddSingleton<SelfHostedInferenceProvider>();

        services.AddSingleton<DynamicInferenceProviderRouter>(static serviceProvider =>
        {
            var baseline = CreateBaselineProvider(serviceProvider);
            var selfHosted = serviceProvider.GetRequiredService<SelfHostedInferenceProvider>();
            var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
            return new DynamicInferenceProviderRouter(baseline, selfHosted, scopeFactory);
        });

        services.AddSingleton<IInferenceProvider>(static serviceProvider =>
            serviceProvider.GetRequiredService<DynamicInferenceProviderRouter>());

        services.AddSingleton<IInferenceService>(static serviceProvider => new InferenceService(
            serviceProvider.GetRequiredService<IInferenceProvider>(),
            serviceProvider.GetRequiredService<IOptions<InferenceOptions>>().Value,
            serviceProvider.GetRequiredService<TimeProvider>()));

        return services;
    }

    /// <summary>Creates the baseline configured <see cref="IInferenceProvider"/> used when no self-hosted profile is actively connected.</summary>
    private static IInferenceProvider CreateBaselineProvider(IServiceProvider serviceProvider)
    {
        var options = serviceProvider.GetRequiredService<IOptions<InferenceOptions>>();
        if (options.Value.Enabled == false)
        {
            return new DisabledInferenceProvider(serviceProvider.GetRequiredService<TimeProvider>());
        }

        var providerMode = options.Value.Provider.Trim();

        if (string.Equals(providerMode, InferenceOptions.OpenAiCompatibleHttpProvider, StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiCompatibleHttpInferenceProvider(
                serviceProvider.GetRequiredService<IHttpClientFactory>(),
                serviceProvider.GetRequiredService<IOptionsMonitor<InferenceOptions>>(),
                serviceProvider.GetRequiredService<TimeProvider>(),
                serviceProvider.GetRequiredService<ILogger<OpenAiCompatibleHttpInferenceProvider>>());
        }

        if (string.Equals(providerMode, InferenceOptions.EmbeddedLlamaSharpProvider, StringComparison.OrdinalIgnoreCase))
        {
            return new EmbeddedLlamaSharpInferenceProvider(
                options,
                serviceProvider.GetRequiredService<TimeProvider>(),
                serviceProvider.GetRequiredService<ILogger<EmbeddedLlamaSharpInferenceProvider>>());
        }

        return new DisabledInferenceProvider(serviceProvider.GetRequiredService<TimeProvider>());
    }
}
