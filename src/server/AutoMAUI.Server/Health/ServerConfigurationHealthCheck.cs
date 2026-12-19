using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Health;

/// <summary>
/// Evaluates core AutoMAUI server configuration readiness without exposing secrets or raw credentials.
/// </summary>
/// <param name="serverOptions">Core host options.</param>
/// <param name="databaseOptions">Database configuration options.</param>
/// <param name="inferenceOptions">Inference provider configuration options.</param>
/// <param name="provisioningOptions">Compute provisioning configuration options.</param>
/// <param name="modelStorageOptions">Model storage configuration options.</param>
internal sealed class ServerConfigurationHealthCheck(
    IOptionsMonitor<ServerOptions> serverOptions,
    IOptionsMonitor<DatabaseOptions> databaseOptions,
    IOptionsMonitor<InferenceOptions> inferenceOptions,
    IOptionsMonitor<ProvisioningOptions> provisioningOptions,
    IOptionsMonitor<ModelStorageOptions> modelStorageOptions) : IHealthCheck
{
    /// <summary>
    /// Validates required server configuration state and emits secret-free configuration metadata.
    /// </summary>
    /// <param name="context">The health check execution context.</param>
    /// <param name="cancellationToken">A token that cancels the check.</param>
    /// <returns>A granular <see cref="HealthCheckResult"/> distinguishing ready and unhealthy configuration states.</returns>
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var server = serverOptions.CurrentValue;
        var database = databaseOptions.CurrentValue;
        var inference = inferenceOptions.CurrentValue;
        var provisioning = provisioningOptions.CurrentValue;
        var models = modelStorageOptions.CurrentValue;

        var databaseConfigured = !string.IsNullOrWhiteSpace(database.ConnectionString);
        var inferenceConfigured = !string.Equals(
            inference.Provider,
            InferenceOptions.DisabledProvider,
            StringComparison.OrdinalIgnoreCase);

        var anyComputeProviderConfigured =
            !string.IsNullOrWhiteSpace(provisioning.RunPod.ApiKey) ||
            !string.IsNullOrWhiteSpace(provisioning.VastAi.ApiKey) ||
            !string.IsNullOrWhiteSpace(provisioning.LambdaCloud.ApiKey) ||
            !string.IsNullOrWhiteSpace(provisioning.Colab.Endpoint);

        var modelSourceConfigured =
            !string.IsNullOrWhiteSpace(models.ModelPath) ||
            (!string.IsNullOrWhiteSpace(models.RepositoryId) && !string.IsNullOrWhiteSpace(models.Filename));

        var isHealthy = !string.IsNullOrWhiteSpace(server.ServiceName) && databaseConfigured;
        var state = isHealthy ? HealthCheckStateNames.Ready : HealthCheckStateNames.Unhealthy;

        var data = new Dictionary<string, object>
        {
            [HealthCheckStateNames.StateKey] = state,
            ["databaseConfigured"] = databaseConfigured,
            ["inferenceProvider"] = inference.Provider,
            ["inferenceConfigured"] = inferenceConfigured,
            ["computeProviderConfigured"] = anyComputeProviderConfigured,
            ["modelSourceConfigured"] = modelSourceConfigured
        };

        return Task.FromResult(isHealthy
            ? HealthCheckResult.Healthy("Core server configuration is valid and ready.", data)
            : HealthCheckResult.Unhealthy("Core server configuration is incomplete.", data: data));
    }
}
