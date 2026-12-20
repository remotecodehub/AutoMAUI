using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check reporting non-secret multi-account provider profile readiness.
/// </summary>
internal sealed class ProviderProfilesHealthCheck(
    IProviderProfileRepository profileRepository,
    ISecretReferenceResolver secretResolver) : IHealthCheck
{
    /// <summary>
    /// Evaluates configured provider profiles and whether their external secret references resolve.
    /// </summary>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var profiles = await profileRepository.ListAsync(provider: null, cancellationToken);
        var enabled = profiles.Where(static p => p.IsEnabled).ToArray();
        var missingSecrets = 0;
        foreach (var profile in enabled)
        {
            if (!string.IsNullOrWhiteSpace(profile.SecretReference) &&
                !await secretResolver.IsPresentAsync(profile.SecretReference, cancellationToken))
            {
                missingSecrets++;
            }
        }

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = missingSecrets == 0
                ? HealthCheckStateNames.Ready
                : HealthCheckStateNames.Unavailable,
            ["totalProfiles"] = profiles.Count,
            ["enabledProfiles"] = enabled.Length,
            ["enabledProfilesMissingSecret"] = missingSecrets
        };

        if (missingSecrets > 0)
        {
            return HealthCheckResult.Degraded(
                $"{missingSecrets} enabled provider profile(s) have unresolved secret references.",
                data: data);
        }

        return HealthCheckResult.Healthy(
            profiles.Count == 0
                ? "No custom provider profiles configured; using environment defaults."
                : $"{enabled.Length} enabled provider profile(s) ready.",
            data);
    }
}
