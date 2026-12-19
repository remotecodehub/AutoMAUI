using System.Net;
using System.Net.Sockets;
using AutoMAUI.Server.Application.Configuration;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Enforces outbound HTTP destination allowlists, scheme rules, header restrictions, and SSRF/DNS-rebinding protections.
/// </summary>
/// <param name="options">The configured HTTP activity security options.</param>
/// <param name="hostAddressResolver">The DNS resolver used to validate and pin destination IP addresses.</param>
internal sealed class HttpDestinationPolicy(
    IOptions<HttpActivityOptions> options,
    IHostAddressResolver hostAddressResolver)
{
    /// <summary>
    /// Sensitive or hop-by-hop headers that workflow steps are never permitted to supply.
    /// </summary>
    private static readonly HashSet<string> ForbiddenHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "Proxy-Authorization",
        "Cookie",
        "Set-Cookie",
        "Host",
        "Connection",
        "Keep-Alive",
        "Transfer-Encoding",
        "Upgrade",
        "TE",
        "Trailer",
        "X-Forwarded-For",
        "X-Forwarded-Host",
        "X-Forwarded-Proto"
    };

    /// <summary>
    /// Determines whether the supplied header name is unconditionally forbidden for workflow HTTP steps.
    /// </summary>
    /// <param name="headerName">The header name to inspect.</param>
    /// <returns><see langword="true"/> if forbidden; otherwise <see langword="false"/>.</returns>
    public static bool IsForbiddenHeader(string headerName)
    {
        return string.IsNullOrWhiteSpace(headerName) || ForbiddenHeaders.Contains(headerName.Trim());
    }

    /// <summary>
    /// Validates a URL against scheme, userinfo, and host allowlist rules without performing network I/O.
    /// </summary>
    /// <param name="rawUrl">The raw URL string.</param>
    /// <param name="uri">Outputs the parsed absolute URI when valid.</param>
    /// <param name="failureReason">Outputs a safe failure reason when invalid.</param>
    /// <returns><see langword="true"/> if the URL satisfies static policy rules; otherwise <see langword="false"/>.</returns>
    public bool TryValidateUri(string? rawUrl, out Uri? uri, out string? failureReason)
    {
        uri = null;

        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            failureReason = "URL must be a valid absolute HTTP or HTTPS URI.";
            return false;
        }

        var settings = options.Value;
        var isHttps = string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var isHttp = string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttps && !isHttp)
        {
            failureReason = "Only HTTP and HTTPS schemes are supported.";
            return false;
        }

        if (settings.RequireHttps && !isHttps)
        {
            failureReason = "HTTPS is required by server HTTP policy.";
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.UserInfo))
        {
            failureReason = "Embedded credentials in URLs are not permitted.";
            return false;
        }

        if (!IsHostAllowed(parsed.Host, settings))
        {
            failureReason = $"Destination host '{parsed.Host}' is not in the configured allowlist.";
            return false;
        }

        if (!settings.AllowPrivateNetworkAddresses &&
            IPAddress.TryParse(parsed.Host, out var literalAddress) &&
            IsProhibitedIpAddress(literalAddress))
        {
            failureReason = "Destination IP address is prohibited by server network policy.";
            return false;
        }

        uri = parsed;
        failureReason = null;
        return true;
    }

    /// <summary>
    /// Validates a request header name and value against the server allowlist and blocklist.
    /// </summary>
    /// <param name="headerName">The header name.</param>
    /// <param name="headerValue">The header value.</param>
    /// <param name="failureReason">Outputs a safe failure reason when invalid.</param>
    /// <returns><see langword="true"/> if the header is allowed; otherwise <see langword="false"/>.</returns>
    public bool TryValidateHeader(string headerName, string? headerValue, out string? failureReason)
    {
        if (string.IsNullOrWhiteSpace(headerName))
        {
            failureReason = "HTTP header name cannot be empty.";
            return false;
        }

        var trimmedName = headerName.Trim();
        if (IsForbiddenHeader(trimmedName))
        {
            failureReason = $"HTTP header '{trimmedName}' is forbidden by server security policy.";
            return false;
        }

        var allowed = options.Value.AllowedHeaders ?? [];
        if (!allowed.Any(item => string.Equals(item, trimmedName, StringComparison.OrdinalIgnoreCase)))
        {
            failureReason = $"HTTP header '{trimmedName}' is not in the configured allowed header list.";
            return false;
        }

        if (headerValue is not null && (headerValue.Contains('\r') || headerValue.Contains('\n')))
        {
            failureReason = $"HTTP header '{trimmedName}' contains invalid control characters.";
            return false;
        }

        failureReason = null;
        return true;
    }

    /// <summary>
    /// Validates the destination URI and resolves and verifies every returned IP address before connecting.
    /// </summary>
    /// <param name="uri">The destination URI to validate.</param>
    /// <param name="cancellationToken">A token that cancels DNS resolution.</param>
    /// <returns>A validated <see cref="IPAddress"/> to pin for the outbound socket connection.</returns>
    public async Task<IPAddress> ValidateAndResolveAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (!TryValidateUri(uri.AbsoluteUri, out _, out var failureReason))
        {
            throw new WorkflowActivityExecutionException($"HTTP request blocked: {failureReason}");
        }

        var settings = options.Value;
        IPAddress[] addresses;

        if (IPAddress.TryParse(uri.Host, out var literalIp))
        {
            addresses = [literalIp];
        }
        else
        {
            try
            {
                addresses = await hostAddressResolver.GetHostAddressesAsync(uri.Host, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new WorkflowActivityExecutionException(
                    $"HTTP request failed: unable to resolve host '{uri.Host}'.",
                    exception);
            }
        }

        if (addresses.Length == 0)
        {
            throw new WorkflowActivityExecutionException(
                $"HTTP request failed: host '{uri.Host}' resolved to no addresses.");
        }

        if (!settings.AllowPrivateNetworkAddresses)
        {
            foreach (var address in addresses)
            {
                if (IsProhibitedIpAddress(address))
                {
                    throw new WorkflowActivityExecutionException(
                        "HTTP request blocked: destination resolved to a prohibited network address.");
                }
            }
        }

        return addresses[0];
    }

    /// <summary>
    /// Determines whether an IP address belongs to a loopback, private, link-local, multicast, CGNAT, or reserved range.
    /// </summary>
    /// <param name="address">The IP address to evaluate.</param>
    /// <returns><see langword="true"/> if prohibited; otherwise <see langword="false"/>.</returns>
    public static bool IsProhibitedIpAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) ||
            address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.None) ||
            address.Equals(IPAddress.Broadcast) ||
            address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.IPv6None) ||
            address.IsIPv6LinkLocal ||
            address.IsIPv6SiteLocal ||
            address.IsIPv6Multicast ||
            address.IsIPv6UniqueLocal)
        {
            return true;
        }

        var bytes = address.GetAddressBytes();

        if (address.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            var b0 = bytes[0];
            var b1 = bytes[1];

            // 0.0.0.0/8 (this network), 10.0.0.0/8 (RFC 1918), 127.0.0.0/8 (loopback)
            if (b0 is 0 or 10 or 127)
            {
                return true;
            }

            // 100.64.0.0/10 (CGNAT / shared address space)
            if (b0 == 100 && b1 >= 64 && b1 <= 127)
            {
                return true;
            }

            // 169.254.0.0/16 (link-local / cloud metadata)
            if (b0 == 169 && b1 == 254)
            {
                return true;
            }

            // 172.16.0.0/12 (RFC 1918)
            if (b0 == 172 && b1 >= 16 && b1 <= 31)
            {
                return true;
            }

            // 192.168.0.0/16 (RFC 1918)
            if (b0 == 192 && b1 == 168)
            {
                return true;
            }

            // 224.0.0.0/4 (multicast) and 240.0.0.0/4 (reserved/broadcast)
            if (b0 >= 224)
            {
                return true;
            }

            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            // fc00::/7 (Unique Local Address) or fe80::/10 (Link-Local) or ff00::/8 (Multicast)
            var b0 = bytes[0];
            if ((b0 & 0xFE) == 0xFC || (b0 == 0xFE && (bytes[1] & 0xC0) == 0x80) || b0 == 0xFF)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks whether the supplied host matches an entry in <see cref="HttpActivityOptions.AllowedHosts"/>.
    /// </summary>
    /// <param name="host">The URI host component.</param>
    /// <param name="settings">The active HTTP options.</param>
    /// <returns><see langword="true"/> if allowed; otherwise <see langword="false"/>.</returns>
    private static bool IsHostAllowed(string host, HttpActivityOptions settings)
    {
        if (settings.AllowedHosts is null || settings.AllowedHosts.Length == 0)
        {
            return false;
        }

        return settings.AllowedHosts.Any(allowed =>
            !string.IsNullOrWhiteSpace(allowed) &&
            string.Equals(allowed.Trim(), host, StringComparison.OrdinalIgnoreCase));
    }
}
