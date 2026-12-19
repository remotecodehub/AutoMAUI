using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check verifying JWT signing key and SMTP configuration readiness without exposing secrets.
/// </summary>
internal sealed class SecurityConfigurationHealthCheck(
    IOptions<JwtOptions> jwtOptions,
    IOptions<SmtpOptions> smtpOptions,
    IHostEnvironment environment) : IHealthCheck
{
    /// <summary>
    /// Evaluates JWT and SMTP configuration readiness.
    /// </summary>
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var jwt = jwtOptions.Value;
        var smtp = smtpOptions.Value;

        var jwtConfigured = !string.IsNullOrWhiteSpace(jwt.SigningKey) && jwt.SigningKey.Trim().Length >= 32;
        var smtpConfigured = smtp.IsConfigured;

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = jwtConfigured && smtpConfigured
                ? HealthCheckStateNames.Ready
                : HealthCheckStateNames.Unavailable,
            ["jwtConfigured"] = jwtConfigured,
            ["smtpConfigured"] = smtpConfigured,
            ["smtpHostConfigured"] = !string.IsNullOrWhiteSpace(smtp.Host)
        };

        if (!jwtConfigured && environment.IsProduction())
        {
            data[HealthCheckStateNames.StateKey] = HealthCheckStateNames.Unhealthy;
            return Task.FromResult(HealthCheckResult.Unhealthy("JWT_KEY is missing or insufficient for Production.", data: data));
        }

        if (!jwtConfigured)
        {
            return Task.FromResult(HealthCheckResult.Degraded("JWT_KEY is not configured.", data: data));
        }

        if (!smtpConfigured)
        {
            return Task.FromResult(HealthCheckResult.Degraded("SMTP configuration is incomplete; transactional emails are unavailable.", data: data));
        }

        return Task.FromResult(HealthCheckResult.Healthy("JWT and SMTP security configuration is ready.", data));
    }
}
