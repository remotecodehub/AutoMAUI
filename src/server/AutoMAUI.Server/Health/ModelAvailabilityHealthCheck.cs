using AutoMAUI.Server.Application.Models;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Reports the configuration and local availability state of the managed GGUF model
/// without triggering downloads or exposing Hugging Face credentials.
/// </summary>
/// <param name="modelManagementService">The application model management service.</param>
internal sealed class ModelAvailabilityHealthCheck(
    IModelManagementService modelManagementService) : IHealthCheck
{
    /// <summary>
    /// Evaluates local GGUF model availability and download state.
    /// </summary>
    /// <param name="context">The health check execution context.</param>
    /// <param name="cancellationToken">A token that cancels the check.</param>
    /// <returns>A granular <see cref="HealthCheckResult"/> distinguishing unconfigured, configured, unavailable, unhealthy, and ready states.</returns>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var snapshot = await modelManagementService.GetStatusAsync(cancellationToken);

        var (healthStatus, state, description) = snapshot.State switch
        {
            ModelDownloadState.NotConfigured => (
                HealthStatus.Healthy,
                HealthCheckStateNames.Unconfigured,
                snapshot.SafeMessage),
            ModelDownloadState.Available => (
                HealthStatus.Healthy,
                HealthCheckStateNames.Ready,
                snapshot.SafeMessage),
            ModelDownloadState.Configured or ModelDownloadState.Downloading => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Configured,
                snapshot.SafeMessage),
            ModelDownloadState.Canceled => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Unavailable,
                snapshot.SafeMessage),
            ModelDownloadState.Failed => (
                HealthStatus.Unhealthy,
                HealthCheckStateNames.Unhealthy,
                snapshot.SafeMessage),
            _ => (
                HealthStatus.Degraded,
                HealthCheckStateNames.Unavailable,
                "Model availability state is unknown.")
        };

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = state,
            ["downloadState"] = snapshot.State.ToString(),
            ["isConfigured"] = snapshot.IsConfigured,
            ["isAvailable"] = snapshot.IsAvailable,
            ["hasHuggingFaceToken"] = snapshot.HasHuggingFaceToken
        };

        if (!string.IsNullOrWhiteSpace(snapshot.RepositoryId))
        {
            data["repositoryId"] = snapshot.RepositoryId;
        }

        if (!string.IsNullOrWhiteSpace(snapshot.Filename))
        {
            data["filename"] = snapshot.Filename;
        }

        if (snapshot.FileSizeBytes.HasValue)
        {
            data["fileSizeBytes"] = snapshot.FileSizeBytes.Value;
        }

        return new HealthCheckResult(healthStatus, description, data: data);
    }
}
