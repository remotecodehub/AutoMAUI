using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Registers Infrastructure compute providers (Colab, RunPod, Vast.ai, Lambda Cloud),
/// inference endpoint health checker, CLI process runner, and provisioning repository.
/// </summary>
public static class InfrastructureProvisioningExtensions
{
    /// <summary>
    /// Registers all Stage 09.01 compute provisioning services and named HTTP clients without provisioning any resources at startup.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiProvisioning(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpClient(RunPodComputeProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

        services.AddHttpClient(VastAiComputeProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

        services.AddHttpClient(LambdaCloudComputeProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

        services.AddHttpClient(HttpInferenceEndpointHealthChecker.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });

        services.TryAddSingleton<ICliProcessRunner, SystemCliProcessRunner>();

        services.AddSingleton<IComputeProvider, ColabNotebookComputeProvider>();
        services.AddSingleton<IComputeProvider, KaggleNotebookComputeProvider>();
        services.AddSingleton<IComputeProvider, RunPodComputeProvider>();
        services.AddSingleton<IComputeProvider, VastAiComputeProvider>();
        services.AddSingleton<IComputeProvider, LambdaCloudComputeProvider>();

        services.TryAddSingleton<IComputeProviderRegistry, ComputeProviderRegistry>();
        services.TryAddSingleton<IInferenceEndpointHealthChecker, HttpInferenceEndpointHealthChecker>();
        services.TryAddScoped<IProvisioningRepository, EfProvisioningRepository>();
        services.TryAddScoped<IInferenceProvisioningService>(static sp => new InferenceProvisioningService(
            sp.GetRequiredService<IProvisioningRepository>(),
            sp.GetRequiredService<IComputeProviderRegistry>(),
            sp.GetRequiredService<IInferenceEndpointHealthChecker>(),
            sp.GetRequiredService<IOptions<ProvisioningOptions>>().Value,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetService<AutoMAUI.Server.Application.Provisioning.Ports.IProviderProfileRepository>(),
            sp.GetService<AutoMAUI.Server.Application.Security.ISecretReferenceResolver>()));

        return services;
    }
}
