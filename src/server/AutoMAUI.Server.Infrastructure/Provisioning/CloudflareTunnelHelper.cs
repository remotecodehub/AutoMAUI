using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Domain.Provisioning;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Provides deterministic Cloudflare Tunnel validation, Quick Tunnel URL extraction,
/// and environment configuration helpers for Mode A (ephemeral) and Mode B (named tunnel).
/// </summary>
internal static partial class CloudflareTunnelHelper
{
    /// <summary>
    /// Extracts and validates an ephemeral Cloudflare Quick Tunnel URL (<c>https://*.trycloudflare.com</c>) from runtime or notebook output.
    /// </summary>
    /// <param name="output">Captured stdout/stderr or notebook output text.</param>
    /// <param name="url">The validated HTTPS Quick Tunnel URL when found.</param>
    /// <returns><see langword="true"/> if a valid Quick Tunnel URL was extracted.</returns>
    public static bool TryExtractQuickTunnelUrl(string? output, out string? url)
    {
        url = null;
        if (string.IsNullOrWhiteSpace(output))
        {
            return false;
        }

        var match = QuickTunnelUrlRegex().Match(output);
        if (!match.Success)
        {
            return false;
        }

        var candidate = match.Value.TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        url = candidate;
        return true;
    }

    /// <summary>
    /// Validates Cloudflare Named Tunnel configuration before injecting it into a container environment.
    /// </summary>
    /// <param name="settings">The configured Cloudflare settings.</param>
    /// <param name="publicEndpoint">Resolved HTTPS public endpoint when a hostname is configured.</param>
    /// <param name="errorMessage">Safe validation error message when invalid.</param>
    /// <returns><see langword="true"/> if Named Tunnel settings are valid.</returns>
    public static bool TryValidateNamedTunnel(
        ProvisioningOptions.CloudflareTunnelSettings settings,
        out string? publicEndpoint,
        out string? errorMessage)
    {
        publicEndpoint = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(settings.TunnelToken))
        {
            errorMessage = "CLOUDFLARE_TUNNEL_TOKEN is required when TunnelMode is CloudflareNamedTunnel.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(settings.TunnelHostname))
        {
            var host = settings.TunnelHostname.Trim();
            if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "CLOUDFLARE_TUNNEL_HOSTNAME must use HTTPS or a bare DNS hostname.";
                return false;
            }

            var normalized = host.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? host.TrimEnd('/')
                : $"https://{host.TrimEnd('/')}";

            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
                uri.HostNameType != UriHostNameType.Dns)
            {
                errorMessage = "CLOUDFLARE_TUNNEL_HOSTNAME is not a valid public DNS hostname.";
                return false;
            }

            publicEndpoint = normalized;
        }

        return true;
    }

    /// <summary>
    /// Populates container environment variables for the requested <see cref="TunnelMode"/> without logging secrets.
    /// </summary>
    public static bool TryApplyTunnelEnvironment(
        TunnelMode tunnelMode,
        ProvisioningOptions.CloudflareTunnelSettings settings,
        IDictionary<string, string> environment,
        out string? resolvedPublicEndpoint,
        out string? errorMessage)
    {
        resolvedPublicEndpoint = null;
        errorMessage = null;

        switch (tunnelMode)
        {
            case TunnelMode.None:
                environment["AUTOMAI_TUNNEL_MODE"] = "none";
                return true;

            case TunnelMode.CloudflareQuickTunnel:
                environment["AUTOMAI_TUNNEL_MODE"] = "quick";
                return true;

            case TunnelMode.CloudflareNamedTunnel:
                if (!TryValidateNamedTunnel(settings, out resolvedPublicEndpoint, out errorMessage))
                {
                    return false;
                }

                environment["AUTOMAI_TUNNEL_MODE"] = "named";
                environment["CLOUDFLARE_TUNNEL_TOKEN"] = settings.TunnelToken!.Trim();
                if (!string.IsNullOrWhiteSpace(settings.TunnelName))
                {
                    environment["CLOUDFLARE_TUNNEL_NAME"] = settings.TunnelName.Trim();
                }

                if (!string.IsNullOrWhiteSpace(settings.TunnelHostname))
                {
                    environment["CLOUDFLARE_TUNNEL_HOSTNAME"] = settings.TunnelHostname.Trim();
                }

                return true;

            default:
                errorMessage = $"Unsupported tunnel mode '{tunnelMode}'.";
                return false;
        }
    }

    /// <summary>
    /// Compiled regular expression matching Cloudflare Quick Tunnel HTTPS URLs.
    /// </summary>
    [GeneratedRegex(@"https://[a-zA-Z0-9-]+\.trycloudflare\.com", RegexOptions.CultureInvariant, 100)]
    private static partial Regex QuickTunnelUrlRegex();
}
