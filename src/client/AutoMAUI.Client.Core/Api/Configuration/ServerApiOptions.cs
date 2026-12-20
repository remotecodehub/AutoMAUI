namespace AutoMAUI.Client.Core.Api.Configuration;

/// <summary>
/// Configures HTTP connectivity settings for communicating with the AutoMAUI Server API.
/// </summary>
public sealed class ServerApiOptions
{
    /// <summary>
    /// The configuration section name used to bind <see cref="ServerApiOptions"/>.
    /// </summary>
    public const string SectionName = "ServerApi";

    /// <summary>
    /// The default per-request timeout in seconds for standard API calls.
    /// </summary>
    public const int DefaultRequestTimeoutSeconds = 600;

    /// <summary>
    /// The default timeout in seconds for connectivity health probes.
    /// </summary>
    public const int DefaultHealthCheckTimeoutSeconds = 600;

    /// <summary>
    /// The minimum allowed timeout in seconds.
    /// </summary>
    public const int MinTimeoutSeconds = 10;

    /// <summary>
    /// The maximum allowed request timeout in seconds.
    /// </summary>
    public const int MaxRequestTimeoutSeconds = 600;

    /// <summary>
    /// The maximum allowed health check timeout in seconds.
    /// </summary>
    public const int MaxHealthCheckTimeoutSeconds = 600;

    /// <summary>
    /// Gets or sets the configured AutoMAUI Server base address (HTTP or HTTPS, without embedded credentials).
    /// </summary>
    public string? BaseAddress { get; set; }

    /// <summary>
    /// Gets or sets the per-request timeout in seconds for standard API operations.
    /// </summary>
    public int RequestTimeoutSeconds { get; set; } = DefaultRequestTimeoutSeconds;

    /// <summary>
    /// Gets or sets the timeout in seconds for server health connectivity checks.
    /// </summary>
    public int HealthCheckTimeoutSeconds { get; set; } = DefaultHealthCheckTimeoutSeconds;

    /// <summary>
    /// Gets the bounded request timeout duration.
    /// </summary>
    public TimeSpan RequestTimeout =>
        TimeSpan.FromSeconds(Math.Clamp(RequestTimeoutSeconds, MinTimeoutSeconds, MaxRequestTimeoutSeconds));

    /// <summary>
    /// Gets the bounded health check timeout duration.
    /// </summary>
    public TimeSpan HealthCheckTimeout =>
        TimeSpan.FromSeconds(Math.Clamp(HealthCheckTimeoutSeconds, MinTimeoutSeconds, MaxHealthCheckTimeoutSeconds));

    /// <summary>
    /// Validates and normalizes <see cref="BaseAddress"/> into an absolute HTTP or HTTPS <see cref="Uri"/>
    /// ending with a trailing slash and containing no embedded credentials.
    /// </summary>
    /// <param name="baseUri">When this method returns <see langword="true"/>, contains the normalized base URI.</param>
    /// <param name="validationError">When this method returns <see langword="false"/>, contains a safe user-facing explanation.</param>
    /// <returns><see langword="true"/> if <see cref="BaseAddress"/> is valid; otherwise <see langword="false"/>.</returns>
    public bool TryGetValidatedBaseUri(out Uri? baseUri, out string? validationError)
    {
        baseUri = null;
        validationError = null;

        if (string.IsNullOrWhiteSpace(BaseAddress))
        {
            validationError = "No AutoMAUI Server address is configured for this environment.";
            return false;
        }

        var trimmed = BaseAddress.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed))
        {
            validationError = "The configured AutoMAUI Server address is not a valid absolute URL.";
            return false;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            validationError = "The configured AutoMAUI Server address must use HTTP or HTTPS.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            validationError = "The configured AutoMAUI Server address must not contain embedded credentials.";
            return false;
        }

        if (string.Equals(parsed.Host, "0.0.0.0", StringComparison.Ordinal))
        {
            validationError = "0.0.0.0 is a server listening address and cannot be used as a client API address.";
            return false;
        }

        var normalizedText = parsed.AbsoluteUri.EndsWith('/')
            ? parsed.AbsoluteUri
            : $"{parsed.AbsoluteUri}/";

        baseUri = new Uri(normalizedText, UriKind.Absolute);
        return true;
    }

    /// <summary>
    /// Returns a credential-free display representation of the configured server address.
    /// </summary>
    /// <returns>A safe display string suitable for UI presentation.</returns>
    public string GetSafeDisplayAddress()
    {
        if (string.IsNullOrWhiteSpace(BaseAddress))
        {
            return "Not configured";
        }

        if (!Uri.TryCreate(BaseAddress.Trim(), UriKind.Absolute, out var parsed))
        {
            return "Invalid server address";
        }

        var builder = new UriBuilder(parsed)
        {
            UserName = string.Empty,
            Password = string.Empty,
            Query = string.Empty,
            Fragment = string.Empty
        };

        return builder.Uri.AbsoluteUri.TrimEnd('/');
    }
}
