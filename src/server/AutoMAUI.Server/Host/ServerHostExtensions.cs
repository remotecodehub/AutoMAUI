using System.Diagnostics;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Application.Persistence;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Composition;
using AutoMAUI.Server.Errors;
using AutoMAUI.Server.Health;
using AutoMAUI.Server.Manifests;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;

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
    /// Rate limiter policy name protecting public authentication endpoints.
    /// </summary>
    internal const string AuthRateLimitPolicyName = "AutoMauiAuthRateLimit";

    /// <summary>
    /// The development-only CORS policy name permitting the standalone Blazor WebAssembly dev host.
    /// </summary>
    internal const string DevelopmentCorsPolicyName = "AutoMauiDevelopmentWasm";

    /// <summary>
    /// Allowed browser origins for the development-only Blazor WebAssembly host.
    /// </summary>
    private static readonly string[] DevelopmentWasmOrigins =
    [
        "http://localhost:5280",
        "https://localhost:7175"
    ];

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
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IManifestOwnerContext, HttpManifestOwnerContext>();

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

        // Validate Scalar configuration eagerly at startup so invalid values fail fast.
        _ = ScalarConfigurationResolver.IsScalarEnabled(builder.Configuration, builder.Environment);

        builder.Services.AddHealthChecks()
            .AddCheck(
                "self",
                static () => HealthCheckResult.Healthy(
                    "Process is running.",
                    new Dictionary<string, object> { [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Ready }),
                tags: [LiveHealthTag, "core"])
            .AddCheck<ApplicationReadinessHealthCheck>(
                "readiness",
                tags: [ReadyHealthTag, "core"])
            .AddCheck<ServerConfigurationHealthCheck>(
                "server_configuration",
                tags: [ReadyHealthTag, "core"])
            .AddCheck<DatabaseHealthCheck>(
                "database",
                tags: [ReadyHealthTag, "core"])
            .AddCheck<IdentityPersistenceHealthCheck>(
                "identity_persistence",
                tags: [ReadyHealthTag, "core"])
            .AddCheck<SecurityConfigurationHealthCheck>(
                "security_configuration",
                tags: ["core"])
            .AddCheck<InferenceProviderHealthCheck>(
                "inference_provider",
                tags: [ReadyHealthTag, "inference"])
            .AddCheck<ModelAvailabilityHealthCheck>(
                "model_availability",
                tags: [ReadyHealthTag, "inference"])
            .AddCheck<ProviderProfilesHealthCheck>(
                "provider_profiles",
                tags: ["providers"])
            .AddCheck<CloudflareTunnelHealthCheck>(
                "cloudflare_tunnel",
                tags: ["providers", "orchestration"])
            .AddCheck<ProvisioningSubsystemHealthCheck>(
                "provisioning_subsystem",
                tags: ["orchestration", "inference"]);

        builder.Services.AddRateLimiter(static options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter(AuthRateLimitPolicyName, static limiter =>
            {
                limiter.PermitLimit = 30;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
                limiter.QueueLimit = 0;
            });
        });

        builder.Services.AddControllers()
            .AddJsonOptions(static options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });
        builder.Services.AddOpenApi();

        if (builder.Environment.IsDevelopment())
        {
            builder.Services.AddCors(static options =>
            {
                options.AddPolicy(
                    DevelopmentCorsPolicyName,
                    static policy =>
                    {
                        policy
                            .WithOrigins(DevelopmentWasmOrigins)
                            .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS")
                            .WithHeaders("Accept", "Content-Type", "Authorization", "X-Api-Key", HttpManifestOwnerContext.OwnerScopeHeaderName, HttpManifestOwnerContext.ActorHeaderName);
                    });
            });
        }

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

        // Defensive security headers for all HTTP responses.
        app.Use(static async (context, next) =>
        {
            context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
            context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
            context.Response.Headers.TryAdd("Referrer-Policy", "no-referrer");
            await next();
        });

        var serverOptions = app.Services.GetRequiredService<IOptions<ServerOptions>>().Value;
        if (serverOptions.EnableHttpsRedirection)
        {
            app.UseHttpsRedirection();
        }

        if (app.Environment.IsDevelopment())
        {
            app.UseCors(DevelopmentCorsPolicyName);
        }

        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        if (ScalarConfigurationResolver.IsScalarEnabled(app.Configuration, app.Environment))
        {
            app.MapOpenApi();
            app.MapScalarApiReference(ScalarConfigurationResolver.ScalarRoutePrefix, static options =>
            {
                options.Title = "AutoMAUI Server API";
            });
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = static registration => registration.Tags.Contains(LiveHealthTag),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        }).AllowAnonymous();

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = static registration => registration.Tags.Contains(ReadyHealthTag),
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        }).AllowAnonymous();

        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = static _ => true,
            ResponseWriter = HealthCheckResponseWriter.WriteResponseAsync
        }).AllowAnonymous();

        app.MapControllers();

        return app;
    }

    /// <summary>
    /// Explicitly initializes the configured server database using non-destructive migrations when enabled.
    /// </summary>
    /// <param name="app">The built web application.</param>
    /// <param name="cancellationToken">A token that cancels database initialization.</param>
    /// <returns>A task representing the asynchronous initialization operation.</returns>
    public static async Task InitializeAutoMauiDatabaseAsync(
        this WebApplication app,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        var databaseOptions = app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (!databaseOptions.AutoMigrateOnStartup)
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<IWorkflowDatabaseInitializer>();
        await initializer.InitializeAsync(cancellationToken);

        var bootstrapService = scope.ServiceProvider.GetRequiredService<IIdentityBootstrapService>();
        await bootstrapService.BootstrapAsync(cancellationToken);

        var secretMigration = scope.ServiceProvider.GetService<ISecretBootstrapMigrationService>();
        if (secretMigration is not null)
        {
            await secretMigration.MigrateLegacyEnvironmentSecretsAsync(cancellationToken);
        }
    }
}
