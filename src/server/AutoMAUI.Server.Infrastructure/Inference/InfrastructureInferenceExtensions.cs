using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Registers optional GGUF inference providers, HTTP client configuration, and lifecycle services.
/// </summary>
public static class InfrastructureInferenceExtensions
{
    /// <summary>
    /// Registers the configured <see cref="IInferenceProvider"/>, <see cref="IInferenceService"/>, and startup validation.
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

        services.AddSingleton<IInferenceProvider>(static serviceProvider =>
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
        });

        services.AddSingleton<IInferenceService>(static serviceProvider => new InferenceService(
            serviceProvider.GetRequiredService<IInferenceProvider>(),
            serviceProvider.GetRequiredService<IOptions<InferenceOptions>>().Value,
            serviceProvider.GetRequiredService<TimeProvider>()));

        return services;
    }
}
