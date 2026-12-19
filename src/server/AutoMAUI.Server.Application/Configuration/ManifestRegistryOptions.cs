using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Strongly typed configuration options for the Stage 08 custom action manifest registry and public schema provider.
/// </summary>
public sealed class ManifestRegistryOptions
{
    /// <summary>
    /// Configuration section name for manifest registry settings.
    /// </summary>
    public const string SectionName = "ManifestRegistry";

    /// <summary>
    /// Gets or sets the canonical public root manifest URL.
    /// </summary>
    [Required]
    [Url]
    public string PublicManifestUrl { get; set; } = "https://manifest.automaui.tech/automaui.manifest.json";

    /// <summary>
    /// Gets or sets an optional local filesystem path to a canonical root manifest used as fallback when configured.
    /// </summary>
    public string? LocalFallbackManifestPath { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the schema provider may fetch the canonical public manifest over HTTPS.
    /// </summary>
    public bool EnableRemoteSchemaFetch { get; set; } = false;

    /// <summary>
    /// Gets or sets the timeout in seconds for remote public manifest fetches.
    /// </summary>
    [Range(1, 60)]
    public int SchemaFetchTimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Gets or sets how long a validated public manifest schema snapshot is cached in memory, in minutes.
    /// </summary>
    [Range(1, 1440)]
    public int SchemaCacheDurationMinutes { get; set; } = 60;

    /// <summary>
    /// Gets or sets the maximum permitted byte size for the downloaded public root manifest.
    /// </summary>
    [Range(1024, 2_097_152)]
    public int MaxPublicManifestBytes { get; set; } = 524_288;

    /// <summary>
    /// Gets or sets the maximum permitted byte size for a submitted custom action manifest payload.
    /// </summary>
    [Range(1024, 262_144)]
    public int MaxSubmittedManifestBytes { get; set; } = 65_536;

    /// <summary>
    /// Gets or sets the current AutoMAUI Server SemVer version used for manifest compatibility evaluation.
    /// </summary>
    [Required]
    public string ServerVersion { get; set; } = "0.4.0";

    /// <summary>
    /// Gets or sets the current AutoMAUI Server API version string used for manifest compatibility evaluation.
    /// </summary>
    [Required]
    public string ServerApiVersion { get; set; } = "v1";

    /// <summary>
    /// Gets or sets the default ownership/tenant scope used when the host does not supply an authenticated tenant identity.
    /// </summary>
    [Required]
    public string DefaultOwnerScope { get; set; } = "default";
}
