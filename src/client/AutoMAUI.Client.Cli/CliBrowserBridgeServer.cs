using System.Net;
using System.Security.Cryptography;
using System.Text;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.DependencyInjection;
using AutoMAUI.Client.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AutoMAUI.Client.Cli;

/// <summary>
/// Hosts the constrained, loopback-only local HTTP bridge (<c>--bridge &lt;http_endpoint&gt;</c>)
/// enabling the standalone Blazor WebAssembly UI to invoke allowlisted Core workflow operations.
/// </summary>
public sealed class CliBrowserBridgeServer : IAsyncDisposable
{
    /// <summary>Maximum request payload size accepted by the local bridge (256 KB).</summary>
    private const long MaxRequestBodyBytes = 256 * 1024;

    /// <summary>CORS policy name restricted to explicitly configured browser origins.</summary>
    private const string BridgeCorsPolicyName = "AutoMauiCliBridge";

    /// <summary>The underlying Kestrel web application host.</summary>
    private readonly WebApplication _app;

    /// <summary>Initializes a new instance of the <see cref="CliBrowserBridgeServer"/> class.</summary>
    private CliBrowserBridgeServer(WebApplication app, string sessionToken, string serverEndpoint)
    {
        _app = app;
        SessionToken = sessionToken;
        ServerEndpoint = serverEndpoint;
    }

    /// <summary>Gets the cryptographically random session pairing token required in <c>X-AutoMAUI-Bridge-Token</c>.</summary>
    public string SessionToken { get; }

    /// <summary>Gets the validated AutoMAUI Server base endpoint forwarded by this bridge.</summary>
    public string ServerEndpoint { get; }

    /// <summary>Gets the bound loopback URL once <see cref="StartAsync"/> has completed.</summary>
    public string BoundUrl { get; private set; } = string.Empty;

    /// <summary>
    /// Creates and configures a loopback-only <see cref="CliBrowserBridgeServer"/> instance.
    /// </summary>
    /// <param name="arguments">Validated CLI arguments.</param>
    /// <param name="configureServices">Optional test hook to replace Core API clients with fakes.</param>
    /// <returns>The configured <see cref="CliBrowserBridgeServer"/>.</returns>
    public static CliBrowserBridgeServer Create(
        CliArguments arguments,
        Action<IServiceCollection>? configureServices = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var sessionToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
            // Security requirement: bind strictly to loopback 127.0.0.1, never 0.0.0.0.
            kestrel.Listen(IPAddress.Loopback, arguments.BridgePort);
        });

        builder.Services.AddAutoMauiClientCore(
            hostKind: ClientHostKind.Cli,
            configureApi: api => api.BaseAddress = arguments.ServerEndpoint);

        var allowedOrigins = arguments.TrustedOrigins.ToArray();
        builder.Services.AddCors(options =>
        {
            options.AddPolicy(BridgeCorsPolicyName, policy =>
            {
                policy
                    .WithOrigins(allowedOrigins)
                    .WithMethods("GET", "POST", "PUT", "OPTIONS")
                    .WithHeaders("Accept", "Content-Type", HttpBridgeClient.SessionTokenHeaderName);
            });
        });

        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseCors(BridgeCorsPolicyName);

        var expectedTokenBytes = Encoding.UTF8.GetBytes(sessionToken);

        // Enforce DNS rebinding protection, explicit Origin validation, and constant-time session token verification.
        app.Use(async (context, next) =>
        {
            var host = context.Request.Host.Host;
            if (!IsLoopbackHost(host))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { error = "Non-loopback Host header rejected." });
                return;
            }

            if (context.Request.Headers.TryGetValue("Origin", out var originValues))
            {
                var origin = originValues.ToString();
                if (!allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { error = "Untrusted browser Origin rejected." });
                    return;
                }
            }

            if (HttpMethods.IsOptions(context.Request.Method))
            {
                await next();
                return;
            }

            if (!context.Request.Headers.TryGetValue(HttpBridgeClient.SessionTokenHeaderName, out var tokenValues))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Missing bridge session token." });
                return;
            }

            var providedBytes = Encoding.UTF8.GetBytes(tokenValues.ToString().Trim());
            if (providedBytes.Length != expectedTokenBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(providedBytes, expectedTokenBytes))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Invalid bridge session token." });
                return;
            }

            await next();
        });

        MapAllowlistedEndpoints(app, arguments.ServerEndpoint);

        return new CliBrowserBridgeServer(app, sessionToken, arguments.ServerEndpoint);
    }

    /// <summary>Starts the Kestrel loopback listener and records <see cref="BoundUrl"/>.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _app.StartAsync(cancellationToken);
        var addresses = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
        BoundUrl = addresses?.FirstOrDefault() ?? $"http://127.0.0.1:{0}";
    }

    /// <summary>Gracefully stops the local HTTP bridge.</summary>
    public Task StopAsync(CancellationToken cancellationToken = default) => _app.StopAsync(cancellationToken);

    /// <summary>Maps strictly allowlisted workflow and execution operations delegating to Core.</summary>
    private static void MapAllowlistedEndpoints(WebApplication app, string serverEndpoint)
    {
        app.MapGet("/bridge/status", () =>
            Results.Ok(new { status = "Connected", serverEndpoint }));

        app.MapGet("/bridge/workflows", async (IWorkflowsApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.ListAsync(ct)));

        app.MapGet("/bridge/workflows/{id:guid}", async (Guid id, IWorkflowsApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.GetByIdAsync(id, ct)));

        app.MapGet("/bridge/workflows/authoring/catalog", async (IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.GetCatalogAsync(ct)));

        app.MapPost("/bridge/workflows/validate", async (ValidateWorkflowRequest req, IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.ValidateAsync(req, ct)));

        app.MapPost("/bridge/workflows", async (CreateWorkflowRequest req, IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.CreateAsync(req, ct), StatusCodes.Status201Created));

        app.MapPut("/bridge/workflows/{id:guid}", async (Guid id, UpdateWorkflowRequest req, IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.UpdateAsync(id, req, ct)));

        app.MapPost("/bridge/workflows/proposals/generate", async (GenerateWorkflowProposalRequest req, IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.GenerateProposalAsync(req, ct)));

        app.MapPost("/bridge/workflows/proposals/approve", async (ApproveWorkflowProposalRequest req, IWorkflowAuthoringApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.ApproveProposalAsync(req, ct)));

        app.MapPost("/bridge/workflows/{id:guid}/executions", async (Guid id, IWorkflowExecutionsApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.StartLatestAsync(id, ct), StatusCodes.Status201Created));

        app.MapGet("/bridge/executions/{executionId:guid}", async (Guid executionId, IWorkflowExecutionsApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.GetByIdAsync(executionId, ct)));

        app.MapPost("/bridge/executions/{executionId:guid}/cancel", async (Guid executionId, IWorkflowExecutionsApiClient client, CancellationToken ct) =>
            ToHttpResult(await client.CancelAsync(executionId, ct)));
    }

    /// <summary>Converts a Core <see cref="ApiResult{T}"/> into a safe JSON HTTP result.</summary>
    private static IResult ToHttpResult<T>(ApiResult<T> result, int successStatusCode = StatusCodes.Status200OK)
    {
        if (result.IsSuccess)
        {
            return Results.Json(result.Value, statusCode: successStatusCode);
        }

        var error = result.Error!;
        var statusCode = error.StatusCode ?? error.Kind switch
        {
            ApiErrorKind.Validation => StatusCodes.Status400BadRequest,
            ApiErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ApiErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ApiErrorKind.NotFound => StatusCodes.Status404NotFound,
            ApiErrorKind.Conflict => StatusCodes.Status409Conflict,
            ApiErrorKind.Timeout => StatusCodes.Status504GatewayTimeout,
            ApiErrorKind.NetworkUnavailable or ApiErrorKind.ConnectionRefused or ApiErrorKind.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status502BadGateway
        };

        return Results.Json(new
        {
            kind = error.Kind.ToString(),
            message = error.UserMessage,
            traceId = error.TraceId,
            validationErrors = error.ValidationErrors
        }, statusCode: statusCode);
    }

    /// <summary>Checks whether a Host header value refers exclusively to loopback.</summary>
    private static bool IsLoopbackHost(string host) =>
        string.Equals(host, "127.0.0.1", StringComparison.Ordinal) ||
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(host, "::1", StringComparison.Ordinal) ||
        string.Equals(host, "[::1]", StringComparison.Ordinal);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
