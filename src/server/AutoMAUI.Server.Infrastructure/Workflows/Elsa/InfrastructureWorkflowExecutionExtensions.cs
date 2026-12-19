using System.Net;
using System.Net.Sockets;
using AutoMAUI.Server.Application.Configuration;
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
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Registers Elsa Workflows core execution services, activity catalog, translator, HTTP security policy, and execution repository.
/// </summary>
public static class InfrastructureWorkflowExecutionExtensions
{
    /// <summary>
    /// Registers deterministic Elsa Workflows core execution services and Stage 04 automation activity dependencies.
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

        services.AddSingleton<IValidateOptions<HttpActivityOptions>, HttpActivityOptionsValidator>();
        services.AddSingleton<IValidateOptions<DelayActivityOptions>, DelayActivityOptionsValidator>();
        services.TryAddSingleton<IHostAddressResolver, SystemHostAddressResolver>();
        services.AddSingleton<HttpDestinationPolicy>();

        services.AddHttpClient(HttpRequestActivity.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(static serviceProvider =>
            {
                var policy = serviceProvider.GetRequiredService<HttpDestinationPolicy>();
                return CreateSafeHttpHandler(policy);
            });

        services.AddSingleton<IActivityCatalog, DefaultActivityCatalog>();
        services.AddSingleton<ElsaWorkflowTranslator>();
        services.AddScoped<IWorkflowExecutionRepository, EfWorkflowExecutionRepository>();
        services.AddSingleton<IWorkflowExecutionRuntime, ElsaWorkflowExecutionEngine>();

        return services;
    }

    /// <summary>
    /// Creates a <see cref="SocketsHttpHandler"/> with cookies and automatic redirects disabled and DNS-pinned socket connections.
    /// </summary>
    /// <param name="policy">The HTTP destination security policy.</param>
    /// <returns>A configured <see cref="SocketsHttpHandler"/> instance.</returns>
    private static SocketsHttpHandler CreateSafeHttpHandler(HttpDestinationPolicy policy)
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectCallback = async (context, cancellationToken) =>
            {
                IPAddress targetIp;
                if (context.InitialRequestMessage.Options.TryGetValue(
                        HttpRequestActivity.ValidatedAddressOptionKey,
                        out var pinnedIp))
                {
                    targetIp = pinnedIp;
                }
                else
                {
                    var uri = context.InitialRequestMessage.RequestUri
                        ?? throw new WorkflowActivityExecutionException("HTTP request blocked: missing request URI.");
                    targetIp = await policy.ValidateAndResolveAsync(uri, cancellationToken);
                }

                var socket = new Socket(targetIp.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };

                try
                {
                    await socket.ConnectAsync(new IPEndPoint(targetIp, context.DnsEndPoint.Port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
    }
}
