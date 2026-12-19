namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Configuration options controlling idempotent first-run Root administrator creation.
/// </summary>
public sealed class BootstrapAdminOptions
{
    /// <summary>
    /// Configuration section name for bootstrap administrator settings.
    /// </summary>
    public const string SectionName = "BootstrapAdmin";

    /// <summary>
    /// Gets or sets the initial Root administrator email address (<c>SEED_USER_EMAIL</c>).
    /// </summary>
    public string? SeedUserEmail { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether bootstrap must fail cleanly if the temporary credential email cannot be delivered.
    /// Defaults to <see langword="true"/>.
    /// </summary>
    public bool RequireEmailDeliveryOnBootstrap { get; set; } = true;
}
