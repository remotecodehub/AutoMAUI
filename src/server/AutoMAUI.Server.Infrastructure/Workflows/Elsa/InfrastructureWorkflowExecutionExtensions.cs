using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Infrastructure.Persistence;
using Elsa.Common.DistributedHosting.DistributedLocks;
using Elsa.Expressions.Contracts;
using Elsa.Expressions.Features;
using Elsa.Extensions;
using Elsa.Workflows.Features;
using Medallion.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Registers Elsa Workflows core execution services, activity catalog, translator, and execution repository.
/// </summary>
public static class InfrastructureWorkflowExecutionExtensions
{
    /// <summary>
    /// Registers deterministic Elsa Workflows core execution services without exposing Elsa types to outer layers.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiElsaExecution(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var elsaModule = services.CreateModule();
        elsaModule.Use<ExpressionsFeature>();
        elsaModule.Use<WorkflowsFeature>();
        elsaModule.Apply();

        services.TryAddSingleton<IExpressionDescriptorRegistry, InMemoryExpressionDescriptorRegistry>();
        services.TryAddSingleton<IDistributedLockProvider, NoopDistributedSynchronizationProvider>();
        services.AddSingleton<IActivityCatalog, DefaultActivityCatalog>();
        services.AddSingleton<ElsaWorkflowTranslator>();
        services.AddScoped<IWorkflowExecutionRepository, EfWorkflowExecutionRepository>();
        services.AddSingleton<IWorkflowExecutionRuntime, ElsaWorkflowExecutionEngine>();

        return services;
    }
}
