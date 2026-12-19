using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Provides an in-memory ASP.NET Core test host for <see cref="Program"/>.
/// </summary>
/// <param name="environmentName">The hosting environment name to run under.</param>
/// <param name="configurationOverrides">Optional in-memory configuration overrides.</param>
public sealed class TestServerFactory(
    string environmentName = "Production",
    IReadOnlyDictionary<string, string?>? configurationOverrides = null) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Configures the web host environment and optional configuration overrides for tests.
    /// </summary>
    /// <param name="builder">The web host builder to configure.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);

        builder.ConfigureServices(static services =>
        {
            services.AddControllers().AddApplicationPart(typeof(TestFaultController).Assembly);
        });

        if (configurationOverrides is not null)
        {
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(configurationOverrides);
            });
        }
    }
}
