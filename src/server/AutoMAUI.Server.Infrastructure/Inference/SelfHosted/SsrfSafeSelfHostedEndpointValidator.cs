using System.Net;
using System.Net.Sockets;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;

namespace AutoMAUI.Server.Infrastructure.Inference.SelfHosted;

/// <summary>
/// SSRF-hardened destination validator for self-hosted OpenAI-compatible inference endpoints.
/// Always blocks non-HTTP(S) schemes, embedded credentials, cloud metadata hosts/IPs, multicast, and unspecified addresses.
/// Blocks loopback and private RFC1918/ULA ranges unless <c>allowPrivateNetwork</c> is explicitly enabled on the profile.
/// </summary>
/// <param name="hostAddressResolver">DNS host address resolver (reused from Elsa HTTP security).</param>
internal sealed class SsrfSafeSelfHostedEndpointValidator(
    IHostAddressResolver hostAddressResolver) : ISelfHostedEndpointValidator
{
    /// <summary>Known cloud metadata hostnames that are unconditionally prohibited even on private networks.</summary>
    private static readonly HashSet<string> BlockedMetadataHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "metadata.google.internal",
        "metadata.goog",
        "metadata.azure.com",
        "instance-data"
    };

    /// <inheritdoc />
    public async Task<SelfHostedDestinationValidationResult> ValidateDestinationAsync(
        string baseUrl,
        bool allowPrivateNetwork,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return Deny("SELF_HOSTED_URL_REQUIRED", "A self-hosted inference endpoint URL is required.");
        }

        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return Deny("SELF_HOSTED_URL_INVALID_SCHEME", "Endpoint URL must use an absolute http:// or https:// scheme.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return Deny("SELF_HOSTED_URL_EMBEDDED_CREDENTIALS", "Endpoint URL must not contain embedded userinfo credentials. Store API keys in the encrypted Secret Store instead.");
        }

        var host = uri.IdnHost;
        if (string.IsNullOrWhiteSpace(host))
        {
            return Deny("SELF_HOSTED_URL_INVALID_HOST", "Endpoint URL must specify a valid host.");
        }

        if (BlockedMetadataHosts.Contains(host))
        {
            return Deny("SELF_HOSTED_SSRF_METADATA_BLOCKED", $"Destination host '{host}' is blocked by SSRF cloud-metadata protection.");
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(host, out var literalIp))
        {
            addresses = [literalIp];
        }
        else
        {
            try
            {
                addresses = await hostAddressResolver.GetHostAddressesAsync(host, cancellationToken);
            }
            catch (SocketException)
            {
                return Deny("SELF_HOSTED_DNS_FAILED", $"Host '{host}' could not be resolved via DNS.");
            }
        }

        if (addresses.Length == 0)
        {
            return Deny("SELF_HOSTED_DNS_FAILED", $"Host '{host}' resolved to zero IP addresses.");
        }

        foreach (var rawAddress in addresses)
        {
            var address = rawAddress.IsIPv4MappedToIPv6 ? rawAddress.MapToIPv4() : rawAddress;

            if (IsUnconditionallyBlockedAddress(address))
            {
                return Deny(
                    "SELF_HOSTED_SSRF_ADDRESS_BLOCKED",
                    $"Resolved destination IP for '{host}' is blocked by SSRF protection (metadata, link-local, multicast, or unspecified address).");
            }

            if (!allowPrivateNetwork && IsPrivateOrLoopbackAddress(address))
            {
                return Deny(
                    "SELF_HOSTED_PRIVATE_NETWORK_BLOCKED",
                    $"Host '{host}' resolves to a private/LAN or loopback address. Enable 'Allow Private / LAN Network' on this profile to authorize local or LAN endpoints explicitly.");
            }
        }

        return new SelfHostedDestinationValidationResult(true, uri, null, null);
    }

    /// <summary>Returns <see langword="true"/> for cloud metadata, link-local, multicast, broadcast, or unspecified addresses.</summary>
    internal static bool IsUnconditionallyBlockedAddress(IPAddress address)
    {
        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.Equals(IPAddress.Broadcast))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            // 0.0.0.0/8 (unspecified), 169.254.0.0/16 (link-local / AWS/GCP/Azure metadata), 224.0.0.0/4 (multicast), 240.0.0.0/4 (reserved)
            if (b[0] == 0) return true;
            if (b[0] == 169 && b[1] == 254) return true;
            if (b[0] >= 224) return true;
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
            {
                return true;
            }

            // AWS IMDSv2 IPv6 fd00:ec2::254
            if (string.Equals(address.ToString(), "fd00:ec2::254", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns <see langword="true"/> for loopback, RFC1918 private IPv4, CGNAT 100.64/10, and IPv6 ULA fc00::/7.</summary>
    internal static bool IsPrivateOrLoopbackAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            if (b[0] == 10) return true;
            if (b[0] == 172 && b[1] is >= 16 and <= 31) return true;
            if (b[0] == 192 && b[1] == 168) return true;
            if (b[0] == 100 && b[1] is >= 64 and <= 127) return true;
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            // Unique Local Address fc00::/7
            if ((b[0] & 0xFE) == 0xFC) return true;
        }

        return false;
    }

    /// <summary>Creates a denied destination validation result.</summary>
    private static SelfHostedDestinationValidationResult Deny(string code, string message) =>
        new(false, null, code, message);
}
