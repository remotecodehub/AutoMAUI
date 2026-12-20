using System.Net;
using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Security;

/// <summary>
/// Versioned REST API for managing centrally encrypted provider and operational secrets (<c>/api/v1/secrets</c>).
/// Strictly write-only for secret values: plaintext secrets are never returned in any response.
/// </summary>
[ApiController]
[Route("api/v1/secrets")]
[Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
public sealed class SecretsController(
    ISecretStore secretStore,
    ISecretReferenceResolver secretResolver,
    IOptions<SecretProtectionOptions> secretOptions,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    /// <summary>
    /// Lists non-secret metadata for all stored secrets, optionally filtered by compute provider.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ListAsync(
        [FromQuery] ComputeProviderKind? provider = null,
        CancellationToken cancellationToken = default)
    {
        var items = await secretStore.ListMetadataAsync(provider, cancellationToken);
        return Ok(new { items, count = items.Count });
    }

    /// <summary>
    /// Retrieves non-secret metadata and rotation status for a single secret reference.
    /// </summary>
    [HttpGet("{reference}")]
    public async Task<IActionResult> GetMetadataAsync(string reference, CancellationToken cancellationToken)
    {
        var decoded = Uri.UnescapeDataString(reference);
        var result = await secretStore.GetMetadataAsync(decoded, cancellationToken);
        return result.IsSuccess
            ? Ok(result.Value)
            : Problem(title: "Secret Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Creates a new encrypted secret (write-only) and returns its stable <c>secret:...</c> reference and metadata.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateSecretRequest request,
        CancellationToken cancellationToken)
    {
        if (TryRejectInsecureTransport(out var transportError))
        {
            return transportError!;
        }

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await secretStore.UpsertAsync(
            actorId,
            request.Reference,
            request.Value,
            request.Provider,
            request.Category,
            request.Description,
            overwriteExisting: false,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, metadata => StatusCode(StatusCodes.Status201Created, metadata));
    }

    /// <summary>
    /// Updates or rotates an existing encrypted secret without requiring provider profile recreation or server restart.
    /// </summary>
    [HttpPut("{reference}")]
    public async Task<IActionResult> RotateAsync(
        string reference,
        [FromBody] RotateSecretRequest request,
        CancellationToken cancellationToken)
    {
        if (TryRejectInsecureTransport(out var transportError))
        {
            return transportError!;
        }

        var decoded = Uri.UnescapeDataString(reference);
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await secretStore.UpsertAsync(
            actorId,
            decoded,
            request.Value,
            request.Provider,
            request.Category,
            request.Description,
            overwriteExisting: true,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>
    /// Deletes an encrypted secret from the centralized store.
    /// </summary>
    [HttpDelete("{reference}")]
    public async Task<IActionResult> DeleteAsync(string reference, CancellationToken cancellationToken)
    {
        if (TryRejectInsecureTransport(out var transportError))
        {
            return transportError!;
        }

        var decoded = Uri.UnescapeDataString(reference);
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await secretStore.DeleteAsync(
            actorId,
            decoded,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, _ => NoContent());
    }

    /// <summary>
    /// Validates any <c>secret:...</c> or legacy <c>env:...</c> reference without exposing its value.
    /// </summary>
    [HttpPost("validate")]
    public async Task<IActionResult> ValidateAsync(
        [FromBody] ValidateSecretReferenceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await secretResolver.ValidateAsync(request.Reference, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Enforces HTTPS on remote non-loopback secret write operations when <see cref="SecretProtectionOptions.RequireHttpsForRemoteApi"/> is enabled.
    /// </summary>
    private bool TryRejectInsecureTransport(out IActionResult? errorResult)
    {
        errorResult = null;
        if (!secretOptions.Value.RequireHttpsForRemoteApi || HttpContext.Request.IsHttps)
        {
            return false;
        }

        var remoteIp = HttpContext.Connection.RemoteIpAddress;
        var isLoopback = remoteIp is null || IPAddress.IsLoopback(remoteIp);
        if (isLoopback || hostEnvironment.IsDevelopment())
        {
            return false;
        }

        errorResult = Problem(
            title: "HTTPS Required",
            detail: "Remote Secret Management API write operations require HTTPS.",
            statusCode: StatusCodes.Status400BadRequest);
        return true;
    }

    /// <summary>
    /// Maps an <see cref="ApplicationResult{T}"/> to standard Problem Details or success responses.
    /// </summary>
    private IActionResult MapResult<T>(ApplicationResult<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess)
        {
            return onSuccess(result.Value!);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "Secret Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "Secret Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "Secret Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "Secret Management Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Write-only request payload for creating an encrypted secret.</summary>
    public sealed record CreateSecretRequest(
        string Reference,
        string Value,
        ComputeProviderKind? Provider = null,
        string? Category = null,
        string? Description = null);

    /// <summary>Write-only request payload for rotating or updating an encrypted secret.</summary>
    public sealed record RotateSecretRequest(
        string Value,
        ComputeProviderKind? Provider = null,
        string? Category = null,
        string? Description = null);

    /// <summary>Request payload for validating a secret reference without exposing its value.</summary>
    public sealed record ValidateSecretReferenceRequest(string Reference);
}
