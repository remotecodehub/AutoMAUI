using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Idempotently imports legacy environment-variable provider credentials into the centralized encrypted <see cref="ISecretStore"/>
/// on startup. Never overwrites existing secrets, never logs secret values, and preserves existing <c>env:</c> references.
/// </summary>
internal sealed class SecretBootstrapMigrationService(
    ISecretStore secretStore,
    DurableSecretKeyRing keyRing,
    IConfiguration configuration,
    IOptions<SecretProtectionOptions> secretOptions,
    TimeProvider timeProvider,
    ILogger<SecretBootstrapMigrationService> logger) : ISecretBootstrapMigrationService
{
    /// <summary>
    /// Legacy environment variable mappings imported idempotently into stable <c>secret:legacy.*</c> references.
    /// </summary>
    private static readonly (string EnvKey, string TargetReference, ComputeProviderKind? Provider, string Category, string Description)[] LegacyMappings =
    [
        ("AUTOMAI_COLAB_AUTH_B64", "secret:legacy.colab.auth", ComputeProviderKind.GoogleColab, "ProviderCredential", "Imported from legacy AUTOMAI_COLAB_AUTH_B64"),
        ("AUTOMAI_COLAB_API_KEY", "secret:legacy.colab.apikey", ComputeProviderKind.GoogleColab, "ProviderCredential", "Imported from legacy AUTOMAI_COLAB_API_KEY"),
        ("RUNPOD_API_KEY", "secret:legacy.runpod.apikey", ComputeProviderKind.RunPod, "ProviderCredential", "Imported from legacy RUNPOD_API_KEY"),
        ("VASTAI_API_KEY", "secret:legacy.vastai.apikey", ComputeProviderKind.VastAi, "ProviderCredential", "Imported from legacy VASTAI_API_KEY"),
        ("LAMBDA_API_KEY", "secret:legacy.lambda.apikey", ComputeProviderKind.LambdaCloud, "ProviderCredential", "Imported from legacy LAMBDA_API_KEY"),
        ("KAGGLE_API_TOKEN", "secret:legacy.kaggle.token", ComputeProviderKind.Kaggle, "ProviderCredential", "Imported from legacy KAGGLE_API_TOKEN"),
        ("HF_TOKEN", "secret:legacy.huggingface.token", null, "HuggingFace", "Imported from legacy HF_TOKEN"),
        ("AUTOMAI_INFERENCE_API_KEY", "secret:legacy.inference.apikey", null, "Inference", "Imported from legacy AUTOMAI_INFERENCE_API_KEY"),
        ("TUNNEL_TOKEN", "secret:legacy.cloudflare.tunnel", null, "Tunnel", "Imported from legacy TUNNEL_TOKEN")
    ];

    /// <summary>
    /// Cached latest bootstrap migration report.
    /// </summary>
    private static SecretBootstrapMigrationReport? s_latestReport;

    /// <summary>
    /// Imports any present legacy environment secrets into the encrypted store without overwriting existing entries.
    /// </summary>
    public async Task<SecretBootstrapMigrationReport> MigrateLegacyEnvironmentSecretsAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        if (!secretOptions.Value.AutoImportLegacyEnvSecretsOnStartup)
        {
            var disabled = new SecretBootstrapMigrationReport([], [], now, "Legacy environment secret bootstrap import is disabled.");
            s_latestReport = disabled;
            return disabled;
        }

        if (!keyRing.IsMasterKeyConfigured)
        {
            logger.LogWarning("Skipping legacy environment secret bootstrap import because no master key (AUTOMAI_SECRET_MASTER_KEY or JWT_KEY) is configured.");
            var skippedNoKey = new SecretBootstrapMigrationReport([], [], now, "Skipped legacy secret import: configure AUTOMAI_SECRET_MASTER_KEY (or JWT_KEY) to enable encrypted secret persistence.");
            s_latestReport = skippedNoKey;
            return skippedNoKey;
        }

        var imported = new List<string>();
        var skipped = new List<string>();

        foreach (var (envKey, targetRef, provider, category, description) in LegacyMappings)
        {
            var rawValue = Environment.GetEnvironmentVariable(envKey);
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                rawValue = configuration[envKey];
            }

            if (string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            if (await secretStore.ExistsAsync(targetRef, cancellationToken))
            {
                skipped.Add(targetRef);
                continue;
            }

            var result = await secretStore.UpsertAsync(
                actorUserId: "system",
                targetRef,
                rawValue.Trim(),
                provider,
                category,
                description,
                overwriteExisting: false,
                ipAddress: null,
                cancellationToken);

            if (result.IsSuccess)
            {
                imported.Add(targetRef);
            }
            else
            {
                skipped.Add(targetRef);
            }
        }

        var message = imported.Count == 0 && skipped.Count == 0
            ? "No legacy environment provider secrets detected for bootstrap import."
            : $"Legacy secret bootstrap completed: {imported.Count} imported, {skipped.Count} already present (preserved).";

        logger.LogInformation(
            "Secret bootstrap migration evaluated: {ImportedCount} imported, {SkippedCount} preserved.",
            imported.Count,
            skipped.Count);

        var report = new SecretBootstrapMigrationReport(imported, skipped, now, message);
        s_latestReport = report;
        return report;
    }

    /// <summary>
    /// Returns the most recently evaluated migration report.
    /// </summary>
    public SecretBootstrapMigrationReport? GetLatestReport() => s_latestReport;
}
