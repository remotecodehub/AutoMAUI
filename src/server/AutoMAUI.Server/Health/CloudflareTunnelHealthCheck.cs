using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check reporting Cloudflare Named Tunnel configuration readiness without exposing <c>TUNNEL_TOKEN</c>.
/// </summary>
internal sealed class CloudflareTunnelHealthCheck(ITunnelConfigurationService tunnelService) : IHealthCheck
{
    /// <summary>
    /// Evaluates Cloudflare Named Tunnel readiness.
    /// </summary>
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var status = tunnelService.GetStatus();
        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = status.IsValid
                ? HealthCheckStateNames.Ready
                : HealthCheckStateNames.Unavailable,
            ["mode"] = status.Mode,
            ["tokenConfigured"] = status.TunnelTokenConfigured,
            ["hostnameConfigured"] = !string.IsNullOrWhiteSpace(status.TunnelHostname),
            ["quickTunnelFallbackPermitted"] = status.QuickTunnelFallbackPermitted
        };

        if (status.Mode == "NotConfigured")
        {
            return Task.FromResult(HealthCheckResult.Healthy(status.DiagnosticMessage, data));
        }

        return status.IsValid
            ? Task.FromResult(HealthCheckResult.Healthy(status.DiagnosticMessage, data))
            : Task.FromResult(HealthCheckResult.Degraded(status.DiagnosticMessage, data: data));
    }
}
