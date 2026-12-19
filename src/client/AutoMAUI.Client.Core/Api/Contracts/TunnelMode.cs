namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>
/// Identifies the network exposure / tunnel mode used by a provisioned inference runtime.
/// </summary>
public enum TunnelMode
{
    /// <summary>Direct provider endpoint exposure without Cloudflare Tunnel.</summary>
    None = 0,

    /// <summary>Ephemeral Cloudflare Quick Tunnel requiring no tunnel token.</summary>
    CloudflareQuickTunnel = 1,

    /// <summary>Preconfigured Cloudflare Named Tunnel authenticated via server-side tunnel token.</summary>
    CloudflareNamedTunnel = 2
}
