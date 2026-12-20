using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// Versioned REST API for managing multi-account external compute provider profiles.
/// Never stores or returns raw secrets, and never performs automatic account rotation or fallback.
/// </summary>
/// <param name="profileService">Application provider profile service.</param>
[ApiController]
[Route("api/v1/provider-profiles")]
public sealed class ProviderProfilesController(IProviderProfileService profileService) : ControllerBase
{
    /// <summary>
    /// Lists all configured provider account profiles, optionally filtered by compute provider.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsRead)]
    public async Task<IActionResult> ListAsync(
        [FromQuery] ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        var items = await profileService.ListAsync(provider, cancellationToken);
        return Ok(new { items, count = items.Count });
    }

    /// <summary>
    /// Retrieves a single provider account profile by identifier.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsRead)]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await profileService.GetByIdAsync(id, cancellationToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : Problem(title: "Provider Profile Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Creates a new multi-account provider profile referencing externalized credentials.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsCreate)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateProviderProfileRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await profileService.CreateAsync(
            actorId,
            request.Provider,
            request.Name,
            request.AccountLabel,
            request.SecretReference,
            request.ProviderMetadataJson,
            request.IsDefault,
            request.IsEnabled,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, profile => StatusCode(StatusCodes.Status201Created, profile));
    }

    /// <summary>
    /// Updates an existing provider account profile.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsUpdate)]
    public async Task<IActionResult> UpdateAsync(
        Guid id,
        [FromBody] UpdateProviderProfileRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await profileService.UpdateAsync(
            actorId,
            id,
            request.Name,
            request.AccountLabel,
            request.SecretReference,
            request.ProviderMetadataJson,
            request.IsDefault,
            request.IsEnabled,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>
    /// Sets the specified enabled profile as the explicit default for its provider.
    /// </summary>
    [HttpPost("{id:guid}/set-default")]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsSetDefault)]
    public async Task<IActionResult> SetDefaultAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await profileService.SetDefaultAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>
    /// Explicitly validates a provider profile's configuration, credential structure, and optionally live provider acceptance.
    /// </summary>
    [HttpPost("{id:guid}/validate")]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsValidate)]
    public async Task<IActionResult> ValidateAsync(
        Guid id,
        [FromQuery] bool verifyWithProvider = false,
        CancellationToken cancellationToken = default)
    {
        var result = await profileService.ValidateAsync(id, verifyWithProvider, cancellationToken);
        return MapResult(result, Ok);
    }

    /// <summary>
    /// Deletes a provider account profile while preserving historical provisioning operation records.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ProvidersAccountsDelete)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await profileService.DeleteAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, _ => NoContent());
    }

    /// <summary>
    /// Maps an <see cref="ApplicationResult{T}"/> to HTTP Problem Details or success responses.
    /// </summary>
    private IActionResult MapResult<T>(ApplicationResult<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess)
        {
            return onSuccess(result.Value!);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "Provider Profile Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "Provider Profile Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "Provider Profile Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "Provider Profile Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Request payload for creating a provider account profile.</summary>
    public sealed record CreateProviderProfileRequest(
        ComputeProviderKind Provider,
        string Name,
        string? AccountLabel = null,
        string? SecretReference = null,
        string? ProviderMetadataJson = null,
        bool IsDefault = false,
        bool IsEnabled = true);

    /// <summary>Request payload for updating a provider account profile.</summary>
    public sealed record UpdateProviderProfileRequest(
        string Name,
        string? AccountLabel = null,
        string? SecretReference = null,
        string? ProviderMetadataJson = null,
        bool IsDefault = false,
        bool IsEnabled = true);
}
