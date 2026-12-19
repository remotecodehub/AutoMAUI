namespace AutoMAUI.Server.Domain.Provisioning;

/// <summary>
/// Identifies the network exposure / tunnel mode used by a provisioned inference runtime.
/// </summary>
public enum TunnelMode
{
    /// <summary>
    /// Direct provider endpoint exposure without Cloudflare Tunnel.
    /// </summary>
    None = 0,

    /// <summary>
    /// Ephemeral Cloudflare Quick Tunnel (<c>https://*.trycloudflare.com</c>) requiring no tunnel token.
    /// </summary>
    CloudflareQuickTunnel = 1,

    /// <summary>
    /// Preconfigured Cloudflare Named Tunnel authenticated via <c>CLOUDFLARE_TUNNEL_TOKEN</c>.
    /// </summary>
    CloudflareNamedTunnel = 2
}
