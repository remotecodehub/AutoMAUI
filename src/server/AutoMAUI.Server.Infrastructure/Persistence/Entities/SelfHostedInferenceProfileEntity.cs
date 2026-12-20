namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity for self-hosted OpenAI-compatible inference profiles.
/// Never stores plaintext API keys; stores only non-secret metadata and an optional <see cref="SecretReference"/>.
/// </summary>
internal sealed class SelfHostedInferenceProfileEntity
{
    /// <summary>Gets or sets the unique profile identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the display name of the profile.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the normalized uppercase name for uniqueness enforcement.</summary>
    public string NormalizedName { get; set; } = string.Empty;

    /// <summary>Gets or sets the self-hosted backend kind enum value.</summary>
    public int BackendKind { get; set; }

    /// <summary>Gets or sets the normalized base URL.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets whether private/LAN/loopback addresses are explicitly allowed.</summary>
    public bool AllowPrivateNetwork { get; set; }

    /// <summary>Gets or sets whether an API key is required for this endpoint.</summary>
    public bool RequiresApiKey { get; set; }

    /// <summary>Gets or sets the optional reference to the encrypted secret store (never plaintext).</summary>
    public string? SecretReference { get; set; }

    /// <summary>Gets or sets the read-only discovered model identifier from automatic <c>/models</c> discovery.</summary>
    public string? DiscoveredModelId { get; set; }

    /// <summary>Gets or sets the lifecycle/validation status enum value.</summary>
    public int Status { get; set; }

    /// <summary>Gets or sets whether this profile is currently connected as the active dynamic inference provider.</summary>
    public bool IsActive { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the last validation check.</summary>
    public DateTimeOffset? LastValidatedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the last health check.</summary>
    public DateTimeOffset? LastHealthCheckAtUtc { get; set; }

    /// <summary>Gets or sets the last stable machine-readable error code.</summary>
    public string? LastErrorCode { get; set; }

    /// <summary>Gets or sets the last secret-free error message.</summary>
    public string? LastErrorMessage { get; set; }

    /// <summary>Gets or sets the UTC creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets the UTC last-updated timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
