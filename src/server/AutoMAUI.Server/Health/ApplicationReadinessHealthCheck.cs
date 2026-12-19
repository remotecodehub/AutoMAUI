using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Reports whether the ASP.NET Core host has finished starting and is not shutting down.
/// </summary>
/// <param name="applicationLifetime">The host application lifetime notifications.</param>
internal sealed class ApplicationReadinessHealthCheck(IHostApplicationLifetime applicationLifetime) : IHealthCheck
{
    /// <summary>
    /// Evaluates host readiness without relying on external services.
    /// </summary>
    /// <param name="context">The health check execution context.</param>
    /// <param name="cancellationToken">A token that cancels the health check.</param>
    /// <returns>A healthy result when the host is ready to receive requests; otherwise an unhealthy result.</returns>
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (applicationLifetime.ApplicationStopping.IsCancellationRequested)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "Server is shutting down.",
                data: new Dictionary<string, object> { [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Unhealthy }));
        }

        if (!applicationLifetime.ApplicationStarted.IsCancellationRequested)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "Server is starting.",
                data: new Dictionary<string, object> { [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Unavailable }));
        }

        return Task.FromResult(HealthCheckResult.Healthy(
            "Server is ready to receive requests.",
            data: new Dictionary<string, object> { [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Ready }));
    }
}
