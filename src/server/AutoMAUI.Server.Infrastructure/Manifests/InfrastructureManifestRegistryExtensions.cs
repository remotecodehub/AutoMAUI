using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Registers Infrastructure services for Stage 08 custom action manifest validation, schema caching, persistence, and policy boundaries.
/// </summary>
public static class InfrastructureManifestRegistryExtensions
{
    /// <summary>
    /// Registers the schema provider, public-contract validator, EF Core registry repository, execution policy, and workflow validator.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiManifestRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpClient(CachingManifestSchemaProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            });

        services.TryAddSingleton<IManifestSchemaProvider, CachingManifestSchemaProvider>();
        services.TryAddSingleton<ICustomManifestValidator, PublicContractManifestValidator>();
        services.TryAddSingleton<ICustomActionExecutionPolicy, DeclarativeOnlyCustomActionExecutionPolicy>();
        services.TryAddScoped<IManifestOwnerContext, DefaultManifestOwnerContext>();
        services.TryAddScoped<IManifestRegistryRepository, EfManifestRegistryRepository>();
        services.TryAddScoped<IManifestActionWorkflowValidator, ManifestActionWorkflowValidator>();

        return services;
    }
}
