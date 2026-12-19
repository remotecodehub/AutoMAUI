using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Workflows;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Infrastructure.Inference;
using AutoMAUI.Server.Infrastructure.Manifests;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AutoMAUI.Server.Composition;

/// <summary>
/// Centralizes dependency injection registration for the AutoMAUI server.
/// </summary>
public static class ServerCompositionExtensions
{
    /// <summary>
    /// Registers AutoMAUI server application services, persistence adapters, Elsa execution services, and validated options.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The application configuration root.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiServer(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<ServerOptions>()
            .Bind(configuration.GetSection(ServerOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<WorkflowExecutionOptions>()
            .Bind(configuration.GetSection(WorkflowExecutionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<HttpActivityOptions>()
            .Bind(configuration.GetSection(HttpActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DelayActivityOptions>()
            .Bind(configuration.GetSection(DelayActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DataTransformActivityOptions>()
            .Bind(configuration.GetSection(DataTransformActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<InferenceOptions>()
            .Bind(configuration.GetSection(InferenceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ManifestRegistryOptions>()
            .Bind(configuration.GetSection(ManifestRegistryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IWorkflowExecutionService, WorkflowExecutionService>();
        services.AddScoped<IManifestRegistryService, ManifestRegistryService>();
        services.AddAutoMauiPersistence();
        services.AddAutoMauiElsaExecution();
        services.AddAutoMauiInference();
        services.AddAutoMauiManifestRegistry();

        return services;
    }
}
