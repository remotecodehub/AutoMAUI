using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check verifying ASP.NET Core Identity persistence, seeded RBAC roles, and Root bootstrap state.
/// </summary>
/// <param name="healthProbe">Read-only Identity persistence probe.</param>
/// <param name="bootstrapService">Identity bootstrap service holding latest startup status.</param>
internal sealed class IdentityPersistenceHealthCheck(
    ISystemHealthProbe healthProbe,
    IIdentityBootstrapService bootstrapService) : IHealthCheck
{
    /// <summary>
    /// Evaluates Identity tables, RBAC role seeding, and Root bootstrap status.
    /// </summary>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var identity = await healthProbe.CheckIdentityPersistenceAsync(cancellationToken);
        var bootstrap = bootstrapService.GetLatestReport();

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = identity.IsAccessible
                ? HealthCheckStateNames.Ready
                : HealthCheckStateNames.Unhealthy,
            ["roleCount"] = identity.RoleCount,
            ["userCount"] = identity.UserCount,
            ["hasRootUser"] = identity.HasRootUser,
            ["rootMustChangePassword"] = identity.RootMustChangePassword,
            ["bootstrapSucceeded"] = bootstrap?.BootstrapSucceeded ?? true
        };

        if (!identity.IsAccessible)
        {
            return HealthCheckResult.Unhealthy(identity.DiagnosticMessage, data: data);
        }

        if (bootstrap is not null && !bootstrap.BootstrapSucceeded)
        {
            data[HealthCheckStateNames.StateKey] = HealthCheckStateNames.Unavailable;
            return HealthCheckResult.Degraded(bootstrap.DiagnosticMessage, data: data);
        }

        return HealthCheckResult.Healthy(identity.DiagnosticMessage, data);
    }
}
