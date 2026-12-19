using AutoMAUI.Server.Application.Models;
using Microsoft.Extensions.DependencyInjection;

namespace AutoMAUI.Server.Infrastructure.Models;

/// <summary>
/// Registers Infrastructure services for server-owned GGUF model discovery, configuration, and downloads.
/// </summary>
public static class InfrastructureModelManagementExtensions
{
    /// <summary>
    /// Adds the HTTP client and singleton <see cref="IModelManagementService"/> implementation.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiModelManagement(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpClient(ModelManagementService.HttpClientName, static client =>
        {
            client.Timeout = Timeout.InfiniteTimeSpan;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AutoMAUI-Server/1.0");
        });

        services.AddSingleton<IModelManagementService, ModelManagementService>();

        return services;
    }
}
