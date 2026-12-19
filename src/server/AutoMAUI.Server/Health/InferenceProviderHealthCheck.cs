using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Reports the operational health and lifecycle state of the configured inference provider/host
/// without triggering model loading or exposing provider credentials.
/// </summary>
/// <param name="inferenceService">The application inference service.</param>
/// <param name="inferenceOptions">The configured inference options.</param>
internal sealed class InferenceProviderHealthCheck(
    IInferenceService inferenceService,
    IOptionsMonitor<InferenceOptions> inferenceOptions) : IHealthCheck
{
    /// <summary>
    /// Queries the inference provider's current non-blocking status snapshot and maps it to a granular health result.
    /// </summary>
    /// <param name="context">The health check execution context.</param>
    /// <param name="cancellationToken">A token that cancels the check.</param>
    /// <returns>A granular <see cref="HealthCheckResult"/> distinguishing unconfigured, configured, unavailable, unhealthy, and ready states.</returns>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var options = inferenceOptions.CurrentValue;
        var isDisabled = string.Equals(
            options.Provider,
            InferenceOptions.DisabledProvider,
            StringComparison.OrdinalIgnoreCase);

        if (isDisabled)
        {
            var unconfiguredData = new Dictionary<string, object>
            {
                [HealthCheckStateNames.StateKey] = HealthCheckStateNames.Unconfigured,
                ["provider"] = options.Provider,
                ["lifecycleState"] = InferenceProviderState.Stopped.ToString()
            };

            return HealthCheckResult.Healthy(
                "Inference provider is not configured (optional).",
                unconfiguredData);
        }

        var status = await inferenceService.GetStatusAsync(cancellationToken);

        var (healthStatus, state, description) = status.State switch
        {
            InferenceProviderState.Ready => (
                HealthStatus.Healthy,
                HealthCheckStateNames.Ready,
                status.SafeMessage ?? "Configured inference provider is ready."),
            InferenceProviderState.Stopped or InferenceProviderState.Starting or InferenceProviderState.LoadingModel => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Configured,
                status.SafeMessage ?? $"Configured inference provider is in state '{status.State}'."),
            InferenceProviderState.Unavailable => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Unavailable,
                status.SafeMessage ?? "Configured inference provider is currently unavailable."),
            InferenceProviderState.Failed => (
                HealthStatus.Unhealthy,
                HealthCheckStateNames.Unhealthy,
                status.SafeMessage ?? "Configured inference provider is in a failed state."),
            _ => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Unavailable,
                "Inference provider reported an unknown state.")
        };

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = state,
            ["provider"] = status.ProviderName,
            ["lifecycleState"] = status.State.ToString(),
            ["hasModelId"] = !string.IsNullOrWhiteSpace(status.ModelId)
        };

        if (!string.IsNullOrWhiteSpace(status.ModelId))
        {
            data["modelId"] = status.ModelId;
        }

        return new HealthCheckResult(healthStatus, description, data: data);
    }
}
