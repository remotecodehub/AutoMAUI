using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Represents security policy and resource limits for the <c>http.request</c> automation activity.
/// </summary>
public sealed class HttpActivityOptions
{
    /// <summary>
    /// The configuration section name bound to <see cref="HttpActivityOptions"/>.
    /// </summary>
    public const string SectionName = "Automation:Http";

    /// <summary>
    /// Gets or sets the explicit list of permitted destination hostnames. Empty denies all outbound requests by default.
    /// </summary>
    public string[] AllowedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether HTTPS is mandatory for all outbound HTTP requests.
    /// </summary>
    public bool RequireHttps { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether private, loopback, or link-local IP addresses are permitted.
    /// Must remain <see langword="false"/> in production deployments.
    /// </summary>
    public bool AllowPrivateNetworkAddresses { get; set; }

    /// <summary>
    /// Gets or sets the default per-request timeout in seconds when not specified on the step.
    /// </summary>
    [Range(1, 300)]
    public int DefaultTimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Gets or sets the maximum permitted per-request timeout in seconds.
    /// </summary>
    [Range(1, 300)]
    public int MaxTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Gets or sets the maximum permitted request body size in UTF-8 bytes.
    /// </summary>
    [Range(1, 1_048_576)]
    public int MaxRequestBodyBytes { get; set; } = 65_536;

    /// <summary>
    /// Gets or sets the maximum permitted response body size in bytes.
    /// </summary>
    [Range(1, 5_242_880)]
    public int MaxResponseBodyBytes { get; set; } = 262_144;

    /// <summary>
    /// Gets or sets the maximum number of revalidated HTTP redirects to follow.
    /// </summary>
    [Range(0, 5)]
    public int MaxRedirects { get; set; } = 3;

    /// <summary>
    /// Gets or sets the explicit allowlist of request header names that workflow steps may supply.
    /// </summary>
    public string[] AllowedHeaders { get; set; } =
    [
        "Accept",
        "Content-Type",
        "User-Agent",
        "X-Correlation-Id"
    ];
}
