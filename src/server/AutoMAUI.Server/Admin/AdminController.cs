using System.Security.Claims;
using AutoMAUI.Server.Application.Admin;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Admin;

/// <summary>
/// Root-only administrative REST API (<c>/api/v1/admin</c>) for granular state reset (with dry-run preview),
/// allowlisted runtime configuration management (with strict secret masking), safe host-supervisor restart,
/// and security audit history inspection.
/// </summary>
/// <param name="adminService">Root administrative operations service.</param>
/// <param name="auditRepository">Security audit repository for recent event inspection.</param>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Roles = AutoMauiRoles.Root)]
[Produces("application/json")]
public sealed class AdminController(
    IAdminOperationsService adminService,
    ISecurityAuditRepository auditRepository) : ControllerBase
{
    /// <summary>
    /// Previews (when <c>dryRun=true</c>) or executes selected Root-only administrative reset scopes.
    /// Never deletes the SQLite database file, Docker volumes, GGUF models, or encryption key rings.
    /// </summary>
    [HttpPost("reset")]
    [ProducesResponseType<AdminResetReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExecuteResetAsync(
        [FromBody] AdminResetRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "root";
        var result = await adminService.ExecuteResetAsync(
            actorId,
            request,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result);
    }

    /// <summary>
    /// Lists all allowlisted runtime configuration entries with secret values strictly masked.
    /// </summary>
    [HttpGet("config")]
    [ProducesResponseType<IReadOnlyList<RuntimeConfigEntryDescriptor>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RuntimeConfigEntryDescriptor>>> GetRuntimeConfigAsync(
        CancellationToken cancellationToken)
    {
        var items = await adminService.GetRuntimeConfigurationAsync(cancellationToken);
        return Ok(items);
    }

    /// <summary>
    /// Validates and previews proposed changes to allowlisted runtime configuration keys without persisting them.
    /// </summary>
    [HttpPost("config/preview")]
    [ProducesResponseType<RuntimeConfigPreviewResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RuntimeConfigPreviewResult>> PreviewRuntimeConfigAsync(
        [FromBody] PreviewRuntimeConfigRequest request,
        CancellationToken cancellationToken)
    {
        var preview = await adminService.PreviewRuntimeConfigurationAsync(
            request?.Updates ?? [],
            cancellationToken);
        return Ok(preview);
    }

    /// <summary>
    /// Persists validated allowlisted runtime configuration overrides (non-secrets in SQLite, secrets in <see cref="ISecretStore"/>).
    /// </summary>
    [HttpPut("config")]
    [ProducesResponseType<RuntimeConfigApplyResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ApplyRuntimeConfigAsync(
        [FromBody] ApplyRuntimeConfigRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "root";
        var result = await adminService.ApplyRuntimeConfigurationAsync(
            actorId,
            request?.Updates ?? [],
            request?.ConfirmApply ?? false,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result);
    }

    /// <summary>
    /// Returns the status and prerequisites of the host-side restart supervisor integration.
    /// </summary>
    [HttpGet("restart/status")]
    [ProducesResponseType<ServerRestartStatus>(StatusCodes.Status200OK)]
    public ActionResult<ServerRestartStatus> GetRestartStatus()
    {
        return Ok(adminService.GetRestartStatus());
    }

    /// <summary>
    /// Requests a safe, authenticated container restart through the restricted host-side supervisor.
    /// </summary>
    [HttpPost("restart")]
    [ProducesResponseType<ServerRestartResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> RequestSafeRestartAsync(
        [FromBody] SafeRestartRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "root";
        var result = await adminService.RequestSafeRestartAsync(
            actorId,
            request?.ConfirmRestart ?? false,
            request?.Reason,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result);
    }

    /// <summary>
    /// Returns recent secret-free security and administrative audit entries.
    /// </summary>
    [HttpGet("audit")]
    [ProducesResponseType<IReadOnlyList<SecurityAuditEntry>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SecurityAuditEntry>>> GetRecentAuditAsync(
        [FromQuery] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var bounded = Math.Clamp(limit, 1, 250);
        var entries = await auditRepository.ListRecentAsync(bounded, cancellationToken);
        return Ok(entries);
    }

    /// <summary>Maps an <see cref="ApplicationResult{T}"/> into HTTP 200 or Problem Details.</summary>
    private IActionResult MapResult<T>(ApplicationResult<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => $"{e.Code}: {e.Message}").ToArray()))
            {
                Title = "Administrative Operation Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            ApplicationErrorKind.Conflict => Problem(
                title: "Administrative Operation Conflict",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.RuntimeFailure => Problem(
                title: "Administrative Supervisor Error",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status502BadGateway),
            _ => Problem(
                title: "Administrative Operation Error",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Request payload for previewing allowlisted runtime configuration changes.</summary>
    public sealed record PreviewRuntimeConfigRequest(IReadOnlyList<RuntimeConfigUpdateItem> Updates);

    /// <summary>Request payload for applying allowlisted runtime configuration changes.</summary>
    public sealed record ApplyRuntimeConfigRequest(
        IReadOnlyList<RuntimeConfigUpdateItem> Updates,
        bool ConfirmApply = false);

    /// <summary>Request payload for requesting a safe host-supervisor container restart.</summary>
    public sealed record SafeRestartRequest(
        bool ConfirmRestart = false,
        string? Reason = null);
}
