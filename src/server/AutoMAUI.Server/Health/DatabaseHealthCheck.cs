using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check verifying SQLite database connectivity and EF Core migration status.
/// </summary>
/// <param name="healthProbe">Read-only database health probe.</param>
internal sealed class DatabaseHealthCheck(ISystemHealthProbe healthProbe) : IHealthCheck
{
    /// <summary>
    /// Evaluates SQLite connectivity and pending migrations.
    /// </summary>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var result = await healthProbe.CheckDatabaseAsync(cancellationToken);
        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = result.CanConnect && result.PendingMigrationCount == 0
                ? HealthCheckStateNames.Ready
                : result.CanConnect
                    ? HealthCheckStateNames.Unavailable
                    : HealthCheckStateNames.Unhealthy,
            ["appliedMigrations"] = result.AppliedMigrationCount,
            ["pendingMigrations"] = result.PendingMigrationCount
        };

        if (!result.CanConnect)
        {
            return HealthCheckResult.Unhealthy(result.DiagnosticMessage, data: data);
        }

        return result.PendingMigrationCount == 0
            ? HealthCheckResult.Healthy(result.DiagnosticMessage, data)
            : HealthCheckResult.Degraded(result.DiagnosticMessage, data: data);
    }
}
