namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Safe, non-secret status and configuration view of the Cloudflare Named Tunnel integration.
/// Never exposes <c>TUNNEL_TOKEN</c>.
/// </summary>
/// <param name="Mode">Configured effective tunnel mode (<c>NamedTunnel</c>, <c>QuickTunnel</c>, or <c>NotConfigured</c>).</param>
/// <param name="TunnelTokenConfigured">True when <c>TUNNEL_TOKEN</c> / <c>CLOUDFLARE_TUNNEL_TOKEN</c> is present.</param>
/// <param name="TunnelHostname">Configured public hostname from <c>CLOUDFLARE_TUNNEL_HOSTNAME</c>, if any.</param>
/// <param name="TunnelName">Optional configured tunnel name.</param>
/// <param name="QuickTunnelFallbackPermitted">False in Production; true only in Development when explicitly selected.</param>
/// <param name="IsValid">True when the named tunnel configuration is valid and ready for use.</param>
/// <param name="DiagnosticMessage">Safe diagnostic message.</param>
public sealed record TunnelConfigurationStatus(
    string Mode,
    bool TunnelTokenConfigured,
    string? TunnelHostname,
    string? TunnelName,
    bool QuickTunnelFallbackPermitted,
    bool IsValid,
    string DiagnosticMessage);
