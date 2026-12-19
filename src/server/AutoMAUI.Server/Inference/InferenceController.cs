using AutoMAUI.Server.Application.Inference;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Inference;

/// <summary>
/// Exposes minimal REST endpoints for observing inference provider status and requesting best-effort warm-up.
/// </summary>
/// <param name="inferenceService">The application inference lifecycle service.</param>
[ApiController]
[Route("api/inference")]
public sealed class InferenceController(IInferenceService inferenceService) : ControllerBase
{
    /// <summary>
    /// Returns the current inference provider status without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The current <see cref="InferenceStatusResponse"/>.</returns>
    [HttpGet("status")]
    [ProducesResponseType<InferenceStatusResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<InferenceStatusResponse>> GetStatus(CancellationToken cancellationToken)
    {
        var status = await inferenceService.GetStatusAsync(cancellationToken);
        return Ok(MapResponse(status));
    }

    /// <summary>
    /// Requests asynchronous, idempotent best-effort warm-up of the configured inference provider.
    /// Pass <c>wait=false</c> during client startup to return promptly with an accepted/in-progress state.
    /// </summary>
    /// <param name="wait">When <see langword="true"/> (default), awaits warm-up completion; when <see langword="false"/>, returns promptly.</param>
    /// <param name="cancellationToken">A token that cancels waiting for warm-up.</param>
    /// <returns>HTTP 202 when warm-up is still in progress, or HTTP 200 with the resulting status snapshot.</returns>
    [HttpPost("warmup")]
    [ProducesResponseType<InferenceStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<InferenceStatusResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> WarmUp(
        [FromQuery] bool wait = true,
        CancellationToken cancellationToken = default)
    {
        var status = wait
            ? await inferenceService.WarmUpAsync(cancellationToken)
            : await inferenceService.StartWarmUpAsync(cancellationToken);
        var response = MapResponse(status);

        return status.State is InferenceProviderState.Starting or InferenceProviderState.LoadingModel
            ? Accepted(response)
            : Ok(response);
    }

    /// <summary>
    /// Maps an application <see cref="InferenceProviderStatus"/> to an HTTP response DTO.
    /// </summary>
    /// <param name="status">The application status record.</param>
    /// <returns>The mapped <see cref="InferenceStatusResponse"/>.</returns>
    private static InferenceStatusResponse MapResponse(InferenceProviderStatus status)
    {
        return new InferenceStatusResponse(
            status.ProviderName,
            status.State,
            status.ModelId,
            status.Capabilities.SupportsStructuredJson,
            status.Capabilities.SupportsWarmUp,
            status.Capabilities.SupportsStatusCheck,
            status.LastTransitionAtUtc,
            status.SafeMessage);
    }
}
