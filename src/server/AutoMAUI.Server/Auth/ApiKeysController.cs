using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Auth;

/// <summary>
/// Versioned REST API for managing scoped, SHA-256 hashed API keys.
/// Plaintext keys are returned once upon creation and never exposed again.
/// </summary>
/// <param name="apiKeyService">Application API key service.</param>
[ApiController]
[Route("api/v1/api-keys")]
public sealed class ApiKeysController(IApiKeyService apiKeyService) : ControllerBase
{
    /// <summary>
    /// Lists the authoritative set of selectable permission scopes that the caller is permitted to grant to new API keys.
    /// </summary>
    [HttpGet("permissions")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    public IActionResult ListSelectablePermissions()
    {
        IReadOnlyList<string> allowed = User.IsInRole(AutoMauiRoles.Root)
            ? AutoMauiPermissions.All.OrderBy(static p => p, StringComparer.Ordinal).ToArray()
            : User.FindAll(AutoMauiPermissions.ClaimType)
                .Select(static c => c.Value)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static p => p, StringComparer.Ordinal)
                .ToArray();

        return Ok(new { items = allowed, count = allowed.Count });
    }

    /// <summary>
    /// Lists non-secret API key metadata owned by the caller (or all keys for administrators with <c>apikeys.manage</c>).
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    public async Task<IActionResult> ListAsync(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var canManageAll = User.IsInRole(AutoMauiRoles.Root) ||
                           User.HasClaim(AutoMauiPermissions.ClaimType, AutoMauiPermissions.ConfigurationSecretsManage);

        var keys = await apiKeyService.ListAsync(userId, canManageAll, cancellationToken);
        return Ok(new { items = keys, count = keys.Count });
    }

    /// <summary>
    /// Creates a new scoped API key and returns the plaintext key once.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateApiKeyRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        IReadOnlyCollection<string> callerPermissions = User.IsInRole(AutoMauiRoles.Root)
            ? AutoMauiPermissions.All
            : User.FindAll(AutoMauiPermissions.ClaimType).Select(static c => c.Value).ToArray();

        var result = await apiKeyService.CreateAsync(
            userId,
            callerPermissions,
            request.Name,
            request.Scopes,
            request.ExpiresAtUtc,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.IsSuccess)
        {
            return StatusCode(StatusCodes.Status201Created, result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "API Key Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "API Key Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Revokes an existing API key immediately.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    public async Task<IActionResult> RevokeAsync(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var canManageAll = User.IsInRole(AutoMauiRoles.Root) ||
                           User.HasClaim(AutoMauiPermissions.ClaimType, AutoMauiPermissions.ConfigurationSecretsManage);

        var result = await apiKeyService.RevokeAsync(
            id,
            userId,
            canManageAll,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        if (result.IsSuccess)
        {
            return Ok(result.Value);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "API Key Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "API Key Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            _ => Problem(title: "API Key Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Request payload for creating a scoped API key.</summary>
    public sealed record CreateApiKeyRequest(
        string Name,
        IReadOnlyList<string> Scopes,
        DateTimeOffset? ExpiresAtUtc = null);
}
