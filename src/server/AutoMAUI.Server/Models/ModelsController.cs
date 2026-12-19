using AutoMAUI.Server.Application.Models;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Models;

/// <summary>
/// Exposes REST endpoints for server-owned GGUF model discovery, configuration, authenticated download, and status tracking.
/// Never returns or persists Hugging Face credentials.
/// </summary>
/// <param name="modelManagementService">The application model management service.</param>
[ApiController]
[Route("api/v1/models")]
public sealed class ModelsController(IModelManagementService modelManagementService) : ControllerBase
{
    /// <summary>
    /// Returns the current model configuration, availability, and download progress snapshot.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The secret-free <see cref="ModelStatusSnapshot"/>.</returns>
    [HttpGet("status")]
    [Authorize(Policy = AutoMauiPermissions.ModelsRead)]
    [ProducesResponseType<ModelStatusSnapshot>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ModelStatusSnapshot>> GetStatus(CancellationToken cancellationToken)
    {
        var snapshot = await modelManagementService.GetStatusAsync(cancellationToken);
        return Ok(snapshot);
    }

    /// <summary>
    /// Discovers local GGUF model files present in the configured models directory.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>A list of discovered <see cref="LocalModelFileInfo"/> entries.</returns>
    [HttpGet("local")]
    [Authorize(Policy = AutoMauiPermissions.ModelsRead)]
    [ProducesResponseType<IReadOnlyList<LocalModelFileInfo>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LocalModelFileInfo>>> DiscoverLocal(CancellationToken cancellationToken)
    {
        var files = await modelManagementService.DiscoverLocalModelsAsync(cancellationToken);
        return Ok(files);
    }

    /// <summary>
    /// Validates and updates the active GGUF model source configuration.
    /// </summary>
    /// <param name="request">The model configuration payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the updated status, HTTP 400 on validation errors, or HTTP 409 if a download is active.</returns>
    [HttpPut("config")]
    [Authorize(Policy = AutoMauiPermissions.ModelsConfigure)]
    [ProducesResponseType<ModelStatusSnapshot>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Configure(
        [FromBody] ModelConfigurationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await modelManagementService.ConfigureAsync(request, cancellationToken);
        return MapResult(result);
    }

    /// <summary>
    /// Reuses a validated local GGUF file when present, or starts an authenticated Hugging Face download.
    /// </summary>
    /// <param name="request">Optional download overrides and synchronous/asynchronous wait mode.</param>
    /// <param name="cancellationToken">A token that cancels waiting for synchronous downloads.</param>
    /// <returns>HTTP 200 OK when already available or completed, HTTP 202 Accepted when downloading asynchronously, HTTP 400 on validation errors, or HTTP 409 on concurrent download conflict.</returns>
    [HttpPost("download")]
    [Authorize(Policy = AutoMauiPermissions.ModelsDownload)]
    [ProducesResponseType<ModelStatusSnapshot>(StatusCodes.Status200OK)]
    [ProducesResponseType<ModelStatusSnapshot>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Download(
        [FromBody] ModelDownloadRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await modelManagementService.StartDownloadAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            return MapResult(result);
        }

        return result.Snapshot?.State == ModelDownloadState.Downloading
            ? Accepted(result.Snapshot)
            : Ok(result.Snapshot);
    }

    /// <summary>
    /// Requests cancellation of any in-progress model download.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the resulting <see cref="ModelStatusSnapshot"/>.</returns>
    [HttpPost("download/cancel")]
    [Authorize(Policy = AutoMauiPermissions.ModelsConfigure)]
    [ProducesResponseType<ModelStatusSnapshot>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ModelStatusSnapshot>> CancelDownload(CancellationToken cancellationToken)
    {
        var result = await modelManagementService.CancelDownloadAsync(cancellationToken);
        return Ok(result.Snapshot);
    }

    /// <summary>
    /// Maps a <see cref="ModelOperationResult"/> to a standard HTTP response or Problem Details payload.
    /// </summary>
    private IActionResult MapResult(ModelOperationResult result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Snapshot);
        }

        if (result.IsConflict)
        {
            return Problem(
                title: "Model operation conflict",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict);
        }

        foreach (var (key, messages) in result.ValidationErrors)
        {
            foreach (var message in messages)
            {
                ModelState.AddModelError(key, message);
            }
        }

        return ValidationProblem(ModelState);
    }
}
