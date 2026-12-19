using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// HTTP inference adapter targeting an OpenAI-compatible <c>llama.cpp</c> server endpoint without requiring startup availability.
/// </summary>
/// <param name="httpClientFactory">The managed HTTP client factory.</param>
/// <param name="options">The validated inference configuration options.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
/// <param name="logger">The structured logger for safe lifecycle diagnostics.</param>
internal sealed class OpenAiCompatibleHttpInferenceProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<InferenceOptions> options,
    TimeProvider timeProvider,
    ILogger<OpenAiCompatibleHttpInferenceProvider> logger) : IInferenceProvider
{
    /// <summary>
    /// Named <see cref="IHttpClientFactory"/> client configured for inference HTTP requests.
    /// </summary>
    internal const string HttpClientName = "AutoMAUI.InferenceHttp";

    /// <summary>
    /// Lock protecting lifecycle state transitions.
    /// </summary>
    private readonly Lock _stateLock = new();

    /// <summary>
    /// Current provider lifecycle state; initialized lazily as <see cref="InferenceProviderState.Stopped"/>.
    /// </summary>
    private InferenceProviderState _state = InferenceProviderState.Stopped;

    /// <summary>
    /// Timestamp of the latest lifecycle transition.
    /// </summary>
    private DateTimeOffset? _lastTransitionAtUtc = timeProvider.GetUtcNow();

    /// <summary>
    /// Safe diagnostic message associated with the current lifecycle state.
    /// </summary>
    private string? _safeMessage = "Inference provider is idle and has not been warmed up.";

    /// <summary>
    /// Gets the logical provider name.
    /// </summary>
    public string ProviderName => InferenceOptions.OpenAiCompatibleHttpProvider;

    /// <summary>
    /// Gets the capability profile reflecting configured warm-up support.
    /// </summary>
    public InferenceProviderCapabilities Capabilities => new(
        SupportsStructuredJson: true,
        SupportsWarmUp: options.Value.SupportsModelWarmUp,
        SupportsStatusCheck: true);

    /// <summary>
    /// Returns the cached provider lifecycle status without contacting the remote endpoint or loading models.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status check.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SnapshotStatus());
    }

    /// <summary>
    /// Probes the configured OpenAI-compatible endpoint readiness (<c>GET /v1/models</c>) and transitions lifecycle state cleanly.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels warm-up.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.SupportsModelWarmUp)
        {
            return SnapshotStatus();
        }

        Transition(InferenceProviderState.Starting, "Connecting to configured inference endpoint.");
        Transition(InferenceProviderState.LoadingModel, "Verifying model readiness on inference endpoint.");

        var baseUri = new Uri(EnsureTrailingSlash(settings.Endpoint!));
        var modelsUri = new Uri(baseUri, "v1/models");

        using var request = new HttpRequestMessage(HttpMethod.Get, modelsUri);
        AttachOptionalApiKey(request, settings.ApiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Inference warm-up probe returned non-success status {StatusCode}.",
                    (int)response.StatusCode);

                return Transition(
                    InferenceProviderState.Failed,
                    $"Inference endpoint returned HTTP {(int)response.StatusCode} during warm-up.");
            }

            var (body, exceeded) = await ReadBoundedResponseAsync(
                response,
                settings.MaxResponseBytes,
                cancellationToken);

            if (exceeded)
            {
                return Transition(
                    InferenceProviderState.Failed,
                    "Inference warm-up response exceeded configured size limit.");
            }

            if (!IsValidModelsPayload(body))
            {
                return Transition(
                    InferenceProviderState.Failed,
                    "Inference endpoint returned a malformed model readiness response.");
            }

            logger.LogInformation("Inference provider warm-up succeeded for model {ModelId}.", settings.ModelId);
            return Transition(InferenceProviderState.Ready, "Inference provider is ready.");
        }
        catch (OperationCanceledException)
        {
            Transition(InferenceProviderState.Failed, "Inference warm-up was canceled or timed out.");
            throw;
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Inference endpoint is currently unreachable during warm-up.");
            return Transition(
                InferenceProviderState.Unavailable,
                "Inference endpoint is currently unreachable.");
        }
    }

    /// <summary>
    /// Sends a structured JSON chat-completion request to <c>POST /v1/chat/completions</c> and extracts the response content safely.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>A <see cref="StructuredGenerationResult"/> with raw JSON or a safe error.</returns>
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.Value;
        var baseUri = new Uri(EnsureTrailingSlash(settings.Endpoint!));
        var completionsUri = new Uri(baseUri, "v1/chat/completions");

        var payload = new
        {
            model = settings.ModelId,
            temperature = 0,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = request.SystemPrompt },
                new { role = "user", content = request.UserPrompt }
            }
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, completionsUri)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        AttachOptionalApiKey(httpRequest, settings.ApiKey);

        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var response = await client.SendAsync(
                httpRequest,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Inference generation request failed with HTTP status {StatusCode}.",
                    (int)response.StatusCode);

                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ProviderFailure,
                    $"Inference provider returned HTTP {(int)response.StatusCode}.");
            }

            var (responseText, exceeded) = await ReadBoundedResponseAsync(
                response,
                settings.MaxResponseBytes,
                cancellationToken);

            if (exceeded)
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ResponseTooLarge,
                    $"Inference response exceeded the maximum allowed size of {settings.MaxResponseBytes} bytes.");
            }

            if (!TryExtractCompletionContent(responseText, out var content, out var responseModel))
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.InvalidResponse,
                    "Inference provider returned a malformed OpenAI-compatible completion payload.");
            }

            Transition(InferenceProviderState.Ready, "Inference provider is ready.");
            return StructuredGenerationResult.Success(content!, responseModel ?? settings.ModelId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Inference endpoint could not be reached during generation.");
            Transition(InferenceProviderState.Unavailable, "Inference endpoint is currently unreachable.");
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Unavailable,
                "Inference endpoint is currently unreachable.");
        }
    }

    /// <summary>
    /// Captures a thread-safe snapshot of the current lifecycle state.
    /// </summary>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    private InferenceProviderStatus SnapshotStatus()
    {
        lock (_stateLock)
        {
            return new InferenceProviderStatus(
                ProviderName,
                _state,
                options.Value.ModelId,
                Capabilities,
                _lastTransitionAtUtc,
                _safeMessage);
        }
    }

    /// <summary>
    /// Updates lifecycle state and timestamp atomically and returns the resulting status snapshot.
    /// </summary>
    /// <param name="nextState">The next lifecycle state.</param>
    /// <param name="safeMessage">A safe diagnostic message.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/>.</returns>
    private InferenceProviderStatus Transition(InferenceProviderState nextState, string? safeMessage)
    {
        lock (_stateLock)
        {
            _state = nextState;
            _lastTransitionAtUtc = timeProvider.GetUtcNow();
            _safeMessage = safeMessage;

            return new InferenceProviderStatus(
                ProviderName,
                _state,
                options.Value.ModelId,
                Capabilities,
                _lastTransitionAtUtc,
                _safeMessage);
        }
    }

    /// <summary>
    /// Attaches an optional Bearer authorization header without logging the credential.
    /// </summary>
    /// <param name="request">The outgoing HTTP request.</param>
    /// <param name="apiKey">The optional configured API key.</param>
    private static void AttachOptionalApiKey(HttpRequestMessage request, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }
    }

    /// <summary>
    /// Reads an HTTP response body incrementally up to <paramref name="maxBytes"/>.
    /// </summary>
    /// <param name="response">The HTTP response message.</param>
    /// <param name="maxBytes">The maximum permitted response size in bytes.</param>
    /// <param name="cancellationToken">A token that cancels stream reading.</param>
    /// <returns>The decoded UTF-8 string and whether the size cap was exceeded.</returns>
    private static async Task<(string Content, bool ExceededLimit)> ReadBoundedResponseAsync(
        HttpResponseMessage response,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is long contentLength && contentLength > maxBytes)
        {
            return (string.Empty, true);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                return (string.Empty, true);
            }

            buffer.Write(chunk, 0, read);
        }

        return (Encoding.UTF8.GetString(buffer.GetBuffer(), 0, total), false);
    }

    /// <summary>
    /// Validates that a <c>/v1/models</c> response body is a JSON object containing a <c>data</c> array.
    /// </summary>
    /// <param name="json">The raw JSON response text.</param>
    /// <returns><see langword="true"/> if valid; otherwise <see langword="false"/>.</returns>
    private static bool IsValidModelsPayload(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("data", out var data) &&
                   data.ValueKind == JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Extracts <c>choices[0].message.content</c> and optional <c>model</c> from an OpenAI-compatible completion payload.
    /// </summary>
    /// <param name="json">The raw HTTP response body.</param>
    /// <param name="content">Outputs the extracted message content string.</param>
    /// <param name="model">Outputs the optional model identifier reported by the server.</param>
    /// <returns><see langword="true"/> when a non-empty content string was extracted; otherwise <see langword="false"/>.</returns>
    private static bool TryExtractCompletionContent(string json, out string? content, out string? model)
    {
        content = null;
        model = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (root.TryGetProperty("model", out var modelElement) && modelElement.ValueKind == JsonValueKind.String)
            {
                model = modelElement.GetString();
            }

            if (!root.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return false;
            }

            var firstChoice = choices[0];
            if (firstChoice.ValueKind != JsonValueKind.Object ||
                !firstChoice.TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object ||
                !message.TryGetProperty("content", out var contentElement) ||
                contentElement.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            content = contentElement.GetString();
            return !string.IsNullOrWhiteSpace(content);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Ensures a base endpoint URI ends with a trailing slash so relative OpenAI paths resolve accurately.
    /// </summary>
    /// <param name="endpoint">The configured base endpoint URL.</param>
    /// <returns>The normalized base URL ending with <c>/</c>.</returns>
    private static string EnsureTrailingSlash(string endpoint)
    {
        var trimmed = endpoint.Trim();
        return trimmed.EndsWith('/') ? trimmed : $"{trimmed}/";
    }
}
