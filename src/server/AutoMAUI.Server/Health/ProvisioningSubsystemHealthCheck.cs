using AutoMAUI.Server.Application.Provisioning;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Native ASP.NET Core health check reporting orchestration and compute provisioning subsystem readiness
/// without triggering external provisioning or cloud API calls.
/// </summary>
internal sealed class ProvisioningSubsystemHealthCheck(
    IInferenceProvisioningService provisioningService) : IHealthCheck
{
    /// <summary>
    /// Evaluates registered compute providers and active provisioned instance count.
    /// </summary>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var capabilities = provisioningService.GetProviderCapabilities();
        var active = await provisioningService.ListActiveInstancesAsync(cancellationToken);

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Ready,
            ["registeredProviders"] = capabilities.Select(static c => c.Provider.ToString()).ToArray(),
            ["activeInstances"] = active.Count
        };

        return HealthCheckResult.Healthy(
            $"Provisioning subsystem ready ({capabilities.Count} compute providers registered, {active.Count} active instance(s)).",
            data);
    }
}
