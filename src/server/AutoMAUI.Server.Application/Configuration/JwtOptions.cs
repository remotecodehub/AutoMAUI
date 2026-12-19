using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Strongly typed configuration options for JWT Bearer authentication.
/// Signing keys must be supplied through environment variables (<c>JWT_KEY</c>) or secret providers, never hardcoded in source control.
/// </summary>
public sealed class JwtOptions
{
    /// <summary>
    /// Configuration section name for JWT settings.
    /// </summary>
    public const string SectionName = "Jwt";

    /// <summary>
    /// Gets or sets the symmetric signing key (at least 32 bytes / 256 bits recommended; 512-bit Base64 generated for local <c>.env</c>).
    /// Never logged or returned in API responses.
    /// </summary>
    public string? SigningKey { get; set; }

    /// <summary>
    /// Gets or sets the token issuer (<c>iss</c>).
    /// </summary>
    [Required]
    public string Issuer { get; set; } = "AutoMAUI.Server";

    /// <summary>
    /// Gets or sets the token audience (<c>aud</c>).
    /// </summary>
    [Required]
    public string Audience { get; set; } = "AutoMAUI.Client";

    /// <summary>
    /// Gets or sets the access token lifetime in minutes.
    /// </summary>
    [Range(5, 1440)]
    public int AccessTokenExpirationMinutes { get; set; } = 60;

    /// <summary>
    /// Gets or sets the allowed clock skew in seconds when validating token expiration.
    /// </summary>
    [Range(0, 300)]
    public int ClockSkewSeconds { get; set; } = 30;
}
