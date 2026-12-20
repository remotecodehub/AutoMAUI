using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Idempotent startup migration service that imports legacy environment-based provider secrets
/// into the centralized encrypted <see cref="ISecretStore"/> without overwriting existing secrets.
/// </summary>
public interface ISecretBootstrapMigrationService
{
    /// <summary>
    /// Imports configured legacy environment secrets into the encrypted secret store if not already present.
    /// </summary>
    Task<SecretBootstrapMigrationReport> MigrateLegacyEnvironmentSecretsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the most recently computed migration report, if available.
    /// </summary>
    SecretBootstrapMigrationReport? GetLatestReport();
}
