using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Auth;

/// <summary>
/// Administrative REST API for listing users, managing RBAC role assignments, enabling/disabling accounts, and reading security audit entries.
/// Protects Root accounts against demotion, removal, or disabling through ordinary endpoints.
/// </summary>
[ApiController]
[Route("api/v1/users")]
public sealed class UsersController(
    IAuthService authService,
    ISecurityAuditRepository auditRepository) : ControllerBase
{
    /// <summary>
    /// Lists all registered users and their assigned roles.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.IdentityUsersRead)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken)
    {
        var users = await authService.ListUsersAsync(cancellationToken);
        return Ok(new { items = users, count = users.Count });
    }

    /// <summary>
    /// Retrieves a single user by identifier.
    /// </summary>
    [HttpGet("{userId}")]
    [Authorize(Policy = AutoMauiPermissions.IdentityUsersRead)]
    public async Task<IActionResult> GetAsync(string userId, CancellationToken cancellationToken)
    {
        var result = await authService.GetUserAsync(userId, cancellationToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : Problem(title: "User Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Replaces a target user's assigned RBAC roles.
    /// </summary>
    [HttpPut("{userId}/roles")]
    [Authorize(Policy = AutoMauiPermissions.IdentityRolesManage)]
    public async Task<IActionResult> AssignRolesAsync(
        string userId,
        [FromBody] AssignRolesRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var actorIsRoot = User.IsInRole(AutoMauiRoles.Root);

        var result = await authService.AssignRolesAsync(
            actorId,
            actorIsRoot,
            userId,
            request.Roles,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "User Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "RBAC Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "RBAC Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "RBAC Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Enables or disables a target user account.
    /// </summary>
    [HttpPut("{userId}/status")]
    [Authorize(Policy = AutoMauiPermissions.IdentityUsersDisable)]
    public async Task<IActionResult> SetStatusAsync(
        string userId,
        [FromBody] SetUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await authService.SetUserEnabledAsync(
            actorId,
            userId,
            request.IsEnabled,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "User Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "Account Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            _ => Problem(title: "User Status Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Lists recent secret-free security audit entries.
    /// </summary>
    [HttpGet("audit")]
    [Authorize(Policy = AutoMauiPermissions.AuditRead)]
    public async Task<IActionResult> ListAuditAsync([FromQuery] int limit = 100, CancellationToken cancellationToken = default)
    {
        var entries = await auditRepository.ListRecentAsync(limit, cancellationToken);
        return Ok(new { items = entries, count = entries.Count });
    }

    /// <summary>Request payload for replacing a user's RBAC roles.</summary>
    public sealed record AssignRolesRequest(IReadOnlyList<string> Roles);

    /// <summary>Request payload for enabling or disabling a user account.</summary>
    public sealed record SetUserStatusRequest(bool IsEnabled);
}
