using System.Diagnostics;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Errors;
using AutoMAUI.Server.Health;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Host;

/// <summary>
/// Configures HTTP host services and middleware for the AutoMAUI server.
/// </summary>
internal static class ServerHostExtensions
{
    /// <summary>
    /// The tag applied to liveness health checks.
    /// </summary>
    internal const string LiveHealthTag = "live";

    /// <summary>
    /// The tag applied to readiness health checks.
    /// </summary>
    internal const string ReadyHealthTag = "ready";

    /// <summary>
    /// Registers host services, logging options, Problem Details, health checks, and server composition.
    /// </summary>
    /// <param name="builder">The web application builder to configure.</param>
    /// <returns>The configured <see cref="WebApplicationBuilder"/> instance.</returns>
    public static WebApplicationBuilder AddAutoMauiServerHost(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Logging.Configure(static options =>
        {
            options.ActivityTrackingOptions =
                ActivityTrackingOptions.TraceId |
                ActivityTrackingOptions.SpanId;
        });

        builder.Services.AddAutoMauiServer(builder.Configuration);

        builder.Services.AddOptions<HostOptions>()
            .Configure<IOptions<ServerOptions>>(static (hostOptions, serverOptions) =>
            {
                hostOptions.ShutdownTimeout = TimeSpan.FromSeconds(serverOptions.Value.ShutdownTimeoutSeconds);
            });

        builder.Services.AddProblemDetails(static options =>
        {
            options.CustomizeProblemDetails = static context =>
            {
                context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
                context.ProblemDetails.Extensions["traceId"] =
                    Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
            };
        });

        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

        builder.Services.AddHealthChecks()
            .AddCheck(
                "self",
                static () => HealthCheckResult.Healthy("Process is running."),
                tags: [LiveHealthTag])
            .AddCheck<ApplicationReadinessHealthCheck>(
                "readiness",
                tags: [ReadyHealthTag]);

        builder.Services.AddControllers();
        builder.Services.AddOpenApi();

        return builder;
    }

    /// <summary>
    /// Configures the HTTP request pipeline and foundation endpoints for the AutoMAUI server.
    /// </summary>
    /// <param name="app">The web application to configure.</param>
    /// <returns>The configured <see cref="WebApplication"/> instance.</returns>
    public static WebApplication UseAutoMauiServerHost(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        var serverOptions = app.Services.GetRequiredService<IOptions<ServerOptions>>().Value;
        if (serverOptions.EnableHttpsRedirection)
        {
            app.UseHttpsRedirection();
        }

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = static registration => registration.Tags.Contains(LiveHealthTag),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = static registration => registration.Tags.Contains(ReadyHealthTag),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        });

        app.MapControllers();

        return app;
    }
}
