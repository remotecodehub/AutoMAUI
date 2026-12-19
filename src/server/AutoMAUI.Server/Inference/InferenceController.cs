using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Inference;

/// <summary>
/// Exposes REST endpoints for observing inference provider status, requesting best-effort warm-up,
/// and running bounded operational model-testing chat prompts through the Application inference port.
/// </summary>
/// <param name="inferenceService">The application inference lifecycle service.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
[ApiController]
[Route("api/inference")]
public sealed class InferenceController(
    IInferenceService inferenceService,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Maximum permitted prompt length for operational test chat requests.</summary>
    private const int MaxPromptLength = 4000;

    /// <summary>Maximum number of prior conversation turns accepted in a test chat request.</summary>
    private const int MaxHistoryTurns = 10;

    /// <summary>System prompt instructing the model to return a bounded JSON reply object.</summary>
    private const string ChatSystemPrompt =
        "You are an operational assistant for AutoMAUI inference testing. Respond concisely in plain text inside a JSON object with a single string property named \"reply\".";

    /// <summary>
    /// Returns the current inference provider status without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The current <see cref="InferenceStatusResponse"/>.</returns>
    [HttpGet("status")]
    [Authorize(Policy = AutoMauiPermissions.InferenceRead)]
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
    [Authorize(Policy = AutoMauiPermissions.InferenceChat)]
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
    /// Sends a bounded operational test chat prompt through the configured Application inference port.
    /// Never persists chat content or exposes provider credentials.
    /// </summary>
    /// <param name="request">The test chat request payload.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>HTTP 200 OK with the assistant reply and latency, or Problem Details on error.</returns>
    [HttpPost("chat")]
    [Authorize(Policy = AutoMauiPermissions.InferenceChat)]
    [ProducesResponseType<InferenceChatResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    public async Task<IActionResult> Chat(
        [FromBody] InferenceChatRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Prompt))
        {
            ModelState.AddModelError("prompt", "Prompt is required.");
            return ValidationProblem(ModelState);
        }

        var trimmedPrompt = request.Prompt.Trim();
        if (trimmedPrompt.Length > MaxPromptLength)
        {
            ModelState.AddModelError("prompt", $"Prompt must not exceed {MaxPromptLength} characters.");
            return ValidationProblem(ModelState);
        }

        var history = request.History ?? [];
        if (history.Count > MaxHistoryTurns)
        {
            ModelState.AddModelError("history", $"Conversation history must not exceed {MaxHistoryTurns} turns.");
            return ValidationProblem(ModelState);
        }

        var combinedPrompt = BuildPromptWithHistory(trimmedPrompt, history);
        var maxOutputChars = request.MaxTokens.HasValue
            ? Math.Clamp(request.MaxTokens.Value * 4, 64, 16_000)
            : (int?)null;

        var status = await inferenceService.GetStatusAsync(cancellationToken);
        var stopwatch = Stopwatch.StartNew();

        var generationResult = await inferenceService.GenerateStructuredAsync(
            new StructuredGenerationRequest(
                SystemPrompt: ChatSystemPrompt,
                UserPrompt: combinedPrompt,
                SchemaName: "inference_chat_reply",
                RequiredJsonProperties: ["reply"],
                MaxOutputCharacters: maxOutputChars),
            cancellationToken);

        stopwatch.Stop();

        if (!generationResult.IsSuccess)
        {
            return ToChatErrorResult(generationResult);
        }

        string reply;
        try
        {
            using var doc = JsonDocument.Parse(generationResult.RawJson!);
            reply = doc.RootElement.TryGetProperty("reply", out var replyProp) && replyProp.ValueKind == JsonValueKind.String
                ? replyProp.GetString() ?? string.Empty
                : generationResult.RawJson!;
        }
        catch (JsonException)
        {
            return Problem(
                title: "Inference provider returned an invalid chat response.",
                statusCode: StatusCodes.Status502BadGateway);
        }

        return Ok(new InferenceChatResponse(
            status.ProviderName,
            generationResult.ModelId ?? status.ModelId,
            reply,
            Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
            timeProvider.GetUtcNow()));
    }

    /// <summary>
    /// Combines optional bounded conversation history with the latest user prompt.
    /// </summary>
    private static string BuildPromptWithHistory(string prompt, IReadOnlyList<InferenceChatMessageDto> history)
    {
        if (history.Count == 0)
        {
            return prompt;
        }

        var sb = new StringBuilder();
        sb.AppendLine("Conversation history:");
        foreach (var turn in history)
        {
            if (turn is null || string.IsNullOrWhiteSpace(turn.Content))
            {
                continue;
            }

            var role = string.Equals(turn.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "Assistant" : "User";
            sb.Append(role).Append(": ").AppendLine(turn.Content.Trim());
        }

        sb.Append("User: ").Append(prompt);
        return sb.ToString();
    }

    /// <summary>
    /// Maps a failed <see cref="StructuredGenerationResult"/> into a safe Problem Details response.
    /// </summary>
    private IActionResult ToChatErrorResult(StructuredGenerationResult result)
    {
        var (statusCode, title) = result.ErrorKind switch
        {
            InferenceErrorKind.Validation => (StatusCodes.Status400BadRequest, "Invalid inference chat request."),
            InferenceErrorKind.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Inference provider is unavailable."),
            InferenceErrorKind.Timeout => (StatusCodes.Status504GatewayTimeout, "Inference chat request timed out."),
            InferenceErrorKind.Canceled => (StatusCodes.Status499ClientClosedRequest, "Inference chat request was canceled."),
            _ => (StatusCodes.Status502BadGateway, "Inference provider failed to generate a response.")
        };

        return Problem(
            title: title,
            detail: result.SafeErrorMessage,
            statusCode: statusCode);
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
