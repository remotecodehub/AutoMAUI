using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Writes structured JSON responses for health check endpoints.
/// </summary>
internal static class HealthCheckResponseWriter
{
    /// <summary>
    /// Shared JSON serialization options for health responses.
    /// </summary>
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Writes a structured JSON payload representing the supplied <see cref="HealthReport"/>.
    /// </summary>
    /// <param name="httpContext">The current HTTP context.</param>
    /// <param name="report">The evaluated health check report.</param>
    /// <returns>A task representing the asynchronous write operation.</returns>
    public static Task WriteResponseAsync(HttpContext httpContext, HealthReport report)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(report);

        var serverOptions = httpContext.RequestServices.GetService<IOptions<ServerOptions>>()?.Value;
        var environment = httpContext.RequestServices.GetService<IHostEnvironment>();
        var serviceName = serverOptions?.ServiceName ?? "AutoMAUI.Server";
        var includeDetails = !(environment?.IsProduction() ?? false) || (httpContext.User?.Identity?.IsAuthenticated ?? false);

        httpContext.Response.ContentType = "application/json; charset=utf-8";
        httpContext.Response.Headers.CacheControl = "no-store";

        var payload = new
        {
            service = serviceName,
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.ToDictionary(
                static entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString(),
                    state = entry.Value.Data.TryGetValue(HealthCheckStateNames.StateKey, out var stateValue)
                        ? stateValue?.ToString()
                        : entry.Value.Status switch
                        {
                            HealthStatus.Healthy => HealthCheckStateNames.Ready,
                            HealthStatus.Degraded => HealthCheckStateNames.Unavailable,
                            _ => HealthCheckStateNames.Unhealthy
                        },
                    description = includeDetails ? entry.Value.Description : null,
                    durationMs = Math.Round(entry.Value.Duration.TotalMilliseconds, 2),
                    data = includeDetails
                        ? entry.Value.Data
                            .Where(static kv => !string.Equals(kv.Key, HealthCheckStateNames.StateKey, StringComparison.Ordinal))
                            .ToDictionary(static kv => kv.Key, static kv => kv.Value)
                        : new Dictionary<string, object>()
                })
        };

        return JsonSerializer.SerializeAsync(
            httpContext.Response.Body,
            payload,
            SerializerOptions,
            httpContext.RequestAborted);
    }
}
