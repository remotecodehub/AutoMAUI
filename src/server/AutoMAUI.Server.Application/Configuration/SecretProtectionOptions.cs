using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Configuration options for centralized at-rest secret encryption, durable key storage,
/// API transport security, and idempotent legacy environment variable migration.
/// </summary>
public sealed class SecretProtectionOptions
{
    /// <summary>
    /// Configuration section name for secret protection settings.
    /// </summary>
    public const string SectionName = "SecretProtection";

    /// <summary>
    /// Gets or sets the durable filesystem directory where encrypted Data Protection and secret encryption key rings are stored.
    /// In Docker deployments this directory must be mounted on a persistent volume (e.g. <c>/data/keys</c>).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string KeyDirectory { get; set; } = "keys";

    /// <summary>
    /// Gets or sets the stable master key (<c>AUTOMAI_SECRET_MASTER_KEY</c>) used to protect encryption key material at rest.
    /// Never hardcoded, logged, or persisted in SQLite.
    /// </summary>
    public string? MasterKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether remote (non-loopback) Secret Management API write requests must use HTTPS.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool RequireHttpsForRemoteApi { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether legacy provider secrets present in environment variables
    /// should be imported idempotently into the encrypted store on startup without overwriting existing secrets.
    /// </summary>
    public bool AutoImportLegacyEnvSecretsOnStartup { get; set; } = true;
}
