using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Domain.Inference;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Inference;

/// <summary>
/// Versioned REST API (<c>/api/v1/inference/self-hosted</c>) for managing self-hosted OpenAI-compatible
/// inference profiles (llama.cpp, vLLM, LM Studio, Ollama), automatic single-model discovery,
/// encrypted credential rotation, health checks, and dynamic active provider switching without restart.
/// Never returns or logs API keys.
/// </summary>
[ApiController]
[Route("api/v1/inference/self-hosted")]
[Produces("application/json")]
public sealed class SelfHostedInferenceController(
    ISelfHostedInferenceService selfHostedService) : ControllerBase
{
    /// <summary>Lists all configured self-hosted inference profiles without exposing secrets.</summary>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.InferenceRead)]
    [ProducesResponseType<SelfHostedProfileListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SelfHostedProfileListResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var items = await selfHostedService.ListProfilesAsync(cancellationToken);
        return Ok(new SelfHostedProfileListResponse(items, items.Count));
    }

    /// <summary>Retrieves a single self-hosted inference profile by ID without exposing secrets.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.InferenceRead)]
    [ProducesResponseType<SelfHostedProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await selfHostedService.GetProfileAsync(id, cancellationToken);
        return MapResult(result, Ok);
    }

    /// <summary>Creates a new self-hosted inference profile and stores any supplied API key write-only in the encrypted Secret Store.</summary>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType<SelfHostedProfileDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateSelfHostedProfileRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.CreateProfileAsync(
            actorId,
            new CreateSelfHostedProfileCommand(
                request.Name,
                request.BackendKind,
                request.BaseUrl,
                request.AllowPrivateNetwork,
                request.RequiresApiKey,
                request.ApiKey),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, dto => StatusCode(StatusCodes.Status201Created, dto));
    }

    /// <summary>Updates a self-hosted inference profile's URL, settings, and/or write-only encrypted credential.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType<SelfHostedProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(
        Guid id,
        [FromBody] UpdateSelfHostedProfileRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.UpdateProfileAsync(
            actorId,
            id,
            new UpdateSelfHostedProfileCommand(
                request.Name,
                request.BackendKind,
                request.BaseUrl,
                request.AllowPrivateNetwork,
                request.RequiresApiKey,
                request.NewApiKey,
                request.ClearApiKey),
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>Tests connectivity, authentication, SSRF rules, and runs strict single-model discovery via <c>/models</c>.</summary>
    [HttpPost("{id:guid}/validate")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType<SelfHostedValidationResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ValidateAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.ValidateAndDiscoverAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>Checks live endpoint health and model availability for a self-hosted profile.</summary>
    [HttpGet("{id:guid}/health")]
    [Authorize(Policy = AutoMauiPermissions.InferenceRead)]
    [ProducesResponseType<SelfHostedHealthResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckHealthAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await selfHostedService.CheckHealthAsync(id, cancellationToken);
        return MapResult(result, Ok);
    }

    /// <summary>Connects a validated self-hosted profile as the active dynamic inference provider without server restart.</summary>
    [HttpPost("{id:guid}/connect")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType<SelfHostedProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConnectAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.ConnectAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>Disconnects the specified self-hosted profile without deleting its configuration.</summary>
    [HttpPost("{id:guid}/disconnect")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType<SelfHostedProfileDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DisconnectAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.DisconnectAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>Deletes a self-hosted profile and its encrypted API key from the Secret Store.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.ConfigurationSecretsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
        var result = await selfHostedService.DeleteProfileAsync(
            actorId,
            id,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return MapResult(result, _ => NoContent());
    }

    /// <summary>Maps an <see cref="ApplicationResult{T}"/> into HTTP success or Problem Details.</summary>
    private IActionResult MapResult<T>(ApplicationResult<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess)
        {
            return onSuccess(result.Value!);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "Self-Hosted Profile Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "Self-Hosted Profile Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => $"{e.Code}: {e.Message}").ToArray()))
            {
                Title = "Self-Hosted Profile Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "Self-Hosted Inference Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>Response envelope listing self-hosted inference profiles.</summary>
    public sealed record SelfHostedProfileListResponse(IReadOnlyList<SelfHostedProfileDto> Items, int Count);

    /// <summary>Request payload for creating a self-hosted inference profile.</summary>
    public sealed record CreateSelfHostedProfileRequest(
        string Name,
        SelfHostedBackendKind BackendKind,
        string BaseUrl,
        bool AllowPrivateNetwork = false,
        bool RequiresApiKey = false,
        string? ApiKey = null);

    /// <summary>Request payload for updating a self-hosted inference profile.</summary>
    public sealed record UpdateSelfHostedProfileRequest(
        string Name,
        SelfHostedBackendKind BackendKind,
        string BaseUrl,
        bool AllowPrivateNetwork = false,
        bool RequiresApiKey = false,
        string? NewApiKey = null,
        bool ClearApiKey = false);
}
