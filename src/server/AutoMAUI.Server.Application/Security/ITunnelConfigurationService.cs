using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Manages and validates Cloudflare Named Tunnel configuration using <c>TUNNEL_TOKEN</c> and <c>CLOUDFLARE_TUNNEL_HOSTNAME</c>.
/// </summary>
public interface ITunnelConfigurationService
{
    /// <summary>
    /// Returns the current non-secret Cloudflare tunnel configuration status.
    /// </summary>
    TunnelConfigurationStatus GetStatus();

    /// <summary>
    /// Updates non-secret Cloudflare tunnel configuration (hostname and optional tunnel name) at runtime for authorized administrators.
    /// Never accepts or returns <c>TUNNEL_TOKEN</c>.
    /// </summary>
    Task<ApplicationResult<TunnelConfigurationStatus>> UpdateNonSecretConfigurationAsync(
        string actorUserId,
        string? tunnelHostname,
        string? tunnelName,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
