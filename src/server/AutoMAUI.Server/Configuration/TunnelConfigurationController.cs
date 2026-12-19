using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Configuration;

/// <summary>
/// Versioned REST API exposing non-secret Cloudflare Named Tunnel configuration status and authorized runtime updates.
/// Never accepts or exposes <c>TUNNEL_TOKEN</c>.
/// </summary>
/// <param name="tunnelService">Tunnel configuration service.</param>
[ApiController]
[Route("api/v1/configuration/tunnel")]
public sealed class TunnelConfigurationController(ITunnelConfigurationService tunnelService) : ControllerBase
{
    /// <summary>
    /// Returns the non-secret Cloudflare Named Tunnel configuration status.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationRead)]
    public IActionResult GetStatus()
    {
        return Ok(tunnelService.GetStatus());
    }

    /// <summary>
    /// Updates non-secret Cloudflare Named Tunnel metadata (<c>tunnelHostname</c> and <c>tunnelName</c>).
    /// </summary>
    [HttpPut]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationUpdate)]
    public async Task<IActionResult> UpdateAsync(
        [FromBody] UpdateTunnelConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await tunnelService.UpdateNonSecretConfigurationAsync(
            actorId,
            request.TunnelHostname,
            request.TunnelName,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "Tunnel Configuration Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "Tunnel Configuration Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Request payload for updating non-secret Cloudflare Named Tunnel settings.</summary>
    public sealed record UpdateTunnelConfigurationRequest(
        string? TunnelHostname,
        string? TunnelName = null);
}
