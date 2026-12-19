using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Setup;

/// <summary>
/// Versioned REST API exposing the 15-stage progressive first-run setup checklist without revealing secrets.
/// </summary>
/// <param name="setupStatusService">Setup status evaluation service.</param>
[ApiController]
[Route("api/v1/setup")]
public sealed class SetupController(ISetupStatusService setupStatusService) : ControllerBase
{
    /// <summary>
    /// Evaluates and returns the 15-stage progressive setup status report.
    /// </summary>
    [HttpGet("status")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationRead)]
    public async Task<IActionResult> GetStatusAsync(CancellationToken cancellationToken)
    {
        var report = await setupStatusService.GetStatusAsync(cancellationToken);
        return Ok(report);
    }
}
