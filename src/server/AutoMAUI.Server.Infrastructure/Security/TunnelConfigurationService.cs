using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Validates and manages Cloudflare Named Tunnel configuration using <c>TUNNEL_TOKEN</c> and <c>CLOUDFLARE_TUNNEL_HOSTNAME</c>.
/// Rejects silent fallback to Quick Tunnel in Production and never returns <c>TUNNEL_TOKEN</c>.
/// </summary>
/// <param name="provisioningOptions">Configured provisioning options.</param>
/// <param name="hostEnvironment">Host environment for Production vs Development policy enforcement.</param>
/// <param name="auditRepository">Security audit repository.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class TunnelConfigurationService(
    IOptionsMonitor<ProvisioningOptions> provisioningOptions,
    IHostEnvironment hostEnvironment,
    ISecurityAuditRepository auditRepository,
    TimeProvider timeProvider) : ITunnelConfigurationService
{
    /// <summary>
    /// Evaluates the current non-secret Cloudflare tunnel configuration status.
    /// </summary>
    public TunnelConfigurationStatus GetStatus()
    {
        var cf = provisioningOptions.CurrentValue.Cloudflare;
        var hasToken = !string.IsNullOrWhiteSpace(cf.TunnelToken);
        var hostname = string.IsNullOrWhiteSpace(cf.TunnelHostname) ? null : cf.TunnelHostname.Trim();
        var tunnelName = string.IsNullOrWhiteSpace(cf.TunnelName) ? null : cf.TunnelName.Trim();
        var quickFallbackPermitted = hostEnvironment.IsDevelopment();

        if (hasToken && !string.IsNullOrWhiteSpace(hostname))
        {
            var validHost = IsValidHostname(hostname);
            return new TunnelConfigurationStatus(
                Mode: "NamedTunnel",
                TunnelTokenConfigured: true,
                TunnelHostname: hostname,
                TunnelName: tunnelName,
                QuickTunnelFallbackPermitted: quickFallbackPermitted,
                IsValid: validHost,
                DiagnosticMessage: validHost
                    ? $"Cloudflare Named Tunnel is configured for '{hostname}'."
                    : "CLOUDFLARE_TUNNEL_HOSTNAME is not a valid HTTPS hostname.");
        }

        if (hasToken && string.IsNullOrWhiteSpace(hostname))
        {
            return new TunnelConfigurationStatus(
                Mode: "NamedTunnel",
                TunnelTokenConfigured: true,
                TunnelHostname: null,
                TunnelName: tunnelName,
                QuickTunnelFallbackPermitted: quickFallbackPermitted,
                IsValid: false,
                DiagnosticMessage: "TUNNEL_TOKEN is configured, but CLOUDFLARE_TUNNEL_HOSTNAME is missing. Set CLOUDFLARE_TUNNEL_HOSTNAME to complete Named Tunnel setup.");
        }

        if (!hasToken && !string.IsNullOrWhiteSpace(hostname))
        {
            return new TunnelConfigurationStatus(
                Mode: "NamedTunnel",
                TunnelTokenConfigured: false,
                TunnelHostname: hostname,
                TunnelName: tunnelName,
                QuickTunnelFallbackPermitted: quickFallbackPermitted,
                IsValid: false,
                DiagnosticMessage: "CLOUDFLARE_TUNNEL_HOSTNAME is configured, but TUNNEL_TOKEN is missing. No silent fallback to Quick Tunnel is permitted.");
        }

        return new TunnelConfigurationStatus(
            Mode: "NotConfigured",
            TunnelTokenConfigured: false,
            TunnelHostname: null,
            TunnelName: tunnelName,
            QuickTunnelFallbackPermitted: quickFallbackPermitted,
            IsValid: false,
            DiagnosticMessage: hostEnvironment.IsProduction()
                ? "Cloudflare Named Tunnel is not configured. Quick Tunnel fallback is disabled in Production."
                : "Cloudflare Named Tunnel is not configured. Configure TUNNEL_TOKEN and CLOUDFLARE_TUNNEL_HOSTNAME for Named Tunnel mode.");
    }

    /// <summary>
    /// Updates non-secret Cloudflare tunnel settings (<c>TunnelHostname</c> and <c>TunnelName</c>) in memory for the running host.
    /// Never accepts or exposes <c>TUNNEL_TOKEN</c>.
    /// </summary>
    public async Task<ApplicationResult<TunnelConfigurationStatus>> UpdateNonSecretConfigurationAsync(
        string actorUserId,
        string? tunnelHostname,
        string? tunnelName,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(tunnelHostname) && !IsValidHostname(tunnelHostname.Trim()))
        {
            return ApplicationResult<TunnelConfigurationStatus>.ValidationFailed(
                "Invalid Cloudflare tunnel hostname.",
                [new WorkflowValidationError("TUNNEL_HOSTNAME_INVALID", "tunnelHostname", "Must be a valid hostname or HTTPS URL without credentials or path.")]);
        }

        var cf = provisioningOptions.CurrentValue.Cloudflare;
        cf.TunnelHostname = string.IsNullOrWhiteSpace(tunnelHostname) ? null : NormalizeHostname(tunnelHostname.Trim());
        cf.TunnelName = string.IsNullOrWhiteSpace(tunnelName) ? null : tunnelName.Trim();

        await auditRepository.AddAsync(
            SecurityAuditEntry.Create(
                "configuration.tunnel_updated",
                actorUserId: actorUserId,
                targetId: cf.TunnelHostname ?? "none",
                succeeded: true,
                details: $"Updated non-secret Cloudflare tunnel configuration (hostname={cf.TunnelHostname ?? "unset"}, name={cf.TunnelName ?? "unset"}).",
                ipAddress,
                timeProvider.GetUtcNow()),
            cancellationToken);

        return ApplicationResult<TunnelConfigurationStatus>.Success(GetStatus());
    }

    /// <summary>
    /// Validates a hostname or HTTPS URL suitable for <c>CLOUDFLARE_TUNNEL_HOSTNAME</c>.
    /// </summary>
    private static bool IsValidHostname(string raw)
    {
        var normalized = NormalizeHostname(raw);
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 253)
        {
            return false;
        }

        if (normalized.Contains('/') || normalized.Contains('@') || normalized.Contains(' '))
        {
            return false;
        }

        return Uri.CheckHostName(normalized) == UriHostNameType.Dns;
    }

    /// <summary>
    /// Strips an optional <c>https://</c> prefix and trailing slash from a hostname input.
    /// </summary>
    private static string NormalizeHostname(string raw)
    {
        var value = raw.Trim();
        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            value = value[8..];
        }
        else if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            value = value[7..];
        }

        return value.TrimEnd('/');
    }
}
