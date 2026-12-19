using System.Net;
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
/// HTTP inference adapter targeting an OpenAI-compatible <c>llama.cpp</c> server endpoint (local or optional Google Colab tunnel)
/// without requiring startup availability.
/// </summary>
internal sealed class OpenAiCompatibleHttpInferenceProvider : IInferenceProvider
{
    /// <summary>
    /// Named <see cref="IHttpClientFactory"/> client configured for inference HTTP requests.
    /// </summary>
    internal const string HttpClientName = "AutoMAUI.InferenceHttp";

    /// <summary>
    /// Managed HTTP client factory.
    /// </summary>
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Delegate resolving the latest <see cref="InferenceOptions"/> snapshot so endpoint updates take effect cleanly.
    /// </summary>
    private readonly Func<InferenceOptions> _optionsAccessor;

    /// <summary>
    /// Time provider supplying UTC timestamps for lifecycle transitions.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Structured logger for safe lifecycle diagnostics.
    /// </summary>
    private readonly ILogger<OpenAiCompatibleHttpInferenceProvider> _logger;

    /// <summary>
    /// Lock protecting lifecycle state transitions.
    /// </summary>
    private readonly Lock _stateLock = new();

    /// <summary>
    /// Tracks the last observed endpoint string so endpoint changes reset stale availability state.
    /// </summary>
    private string? _lastObservedEndpoint;

    /// <summary>
    /// Current provider lifecycle state; initialized lazily as <see cref="InferenceProviderState.Stopped"/>.
    /// </summary>
    private InferenceProviderState _state = InferenceProviderState.Stopped;

    /// <summary>
    /// Timestamp of the latest lifecycle transition.
    /// </summary>
    private DateTimeOffset? _lastTransitionAtUtc;

    /// <summary>
    /// Safe diagnostic message associated with the current lifecycle state.
    /// </summary>
    private string? _safeMessage = "Inference provider is idle and has not been warmed up.";

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiCompatibleHttpInferenceProvider"/> class with reloadable options.
    /// </summary>
    /// <param name="httpClientFactory">The managed HTTP client factory.</param>
    /// <param name="optionsMonitor">The reloadable inference options monitor.</param>
    /// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
    /// <param name="logger">The structured logger for safe lifecycle diagnostics.</param>
    public OpenAiCompatibleHttpInferenceProvider(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<InferenceOptions> optionsMonitor,
        TimeProvider timeProvider,
        ILogger<OpenAiCompatibleHttpInferenceProvider> logger)
        : this(httpClientFactory, () => optionsMonitor.CurrentValue, timeProvider, logger)
    {
        ArgumentNullException.ThrowIfNull(optionsMonitor);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiCompatibleHttpInferenceProvider"/> class with static options.
    /// </summary>
    /// <param name="httpClientFactory">The managed HTTP client factory.</param>
    /// <param name="options">The validated inference configuration options.</param>
    /// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
    /// <param name="logger">The structured logger for safe lifecycle diagnostics.</param>
    public OpenAiCompatibleHttpInferenceProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<InferenceOptions> options,
        TimeProvider timeProvider,
        ILogger<OpenAiCompatibleHttpInferenceProvider> logger)
        : this(httpClientFactory, () => options.Value, timeProvider, logger)
    {
        ArgumentNullException.ThrowIfNull(options);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAiCompatibleHttpInferenceProvider"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The managed HTTP client factory.</param>
    /// <param name="optionsAccessor">Accessor returning the current <see cref="InferenceOptions"/>.</param>
    /// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
    /// <param name="logger">The structured logger for safe lifecycle diagnostics.</param>
    private OpenAiCompatibleHttpInferenceProvider(
        IHttpClientFactory httpClientFactory,
        Func<InferenceOptions> optionsAccessor,
        TimeProvider timeProvider,
        ILogger<OpenAiCompatibleHttpInferenceProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(optionsAccessor);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _httpClientFactory = httpClientFactory;
        _optionsAccessor = optionsAccessor;
        _timeProvider = timeProvider;
        _logger = logger;
        _lastTransitionAtUtc = timeProvider.GetUtcNow();
        _lastObservedEndpoint = NormalizeEndpoint(optionsAccessor().Endpoint);
    }

    /// <summary>
    /// Gets the logical provider name.
    /// </summary>
    public string ProviderName => InferenceOptions.OpenAiCompatibleHttpProvider;

    /// <summary>
    /// Gets the capability profile reflecting configured warm-up support.
    /// </summary>
    public InferenceProviderCapabilities Capabilities => new(
        SupportsStructuredJson: true,
        SupportsWarmUp: _optionsAccessor().SupportsModelWarmUp,
        SupportsStatusCheck: true);

    /// <summary>
    /// Returns the cached provider lifecycle status without contacting the remote endpoint or loading models.
    /// Resets stale readiness when the configured endpoint has changed.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status check.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = _optionsAccessor();
        SyncEndpointChange(settings);

        if (string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            return Task.FromResult(new InferenceProviderStatus(
                ProviderName,
                InferenceProviderState.Unavailable,
                settings.ModelId,
                Capabilities,
                _lastTransitionAtUtc ?? _timeProvider.GetUtcNow(),
                "Remote inference endpoint is not configured (NotConfigured)."));
        }

        return Task.FromResult(SnapshotStatus());
    }

    /// <summary>
    /// Probes the configured OpenAI-compatible endpoint readiness (<c>GET /v1/models</c>) bounded by
    /// <see cref="InferenceOptions.HealthCheckTimeoutSeconds"/> and transitions lifecycle state cleanly.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels warm-up.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        var settings = _optionsAccessor();
        SyncEndpointChange(settings);

        if (!settings.SupportsModelWarmUp)
        {
            return SnapshotStatus();
        }

        if (string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            return Transition(
                InferenceProviderState.Unavailable,
                "Remote inference endpoint is not configured.");
        }

        Transition(InferenceProviderState.Starting, "Connecting to configured remote inference endpoint.");
        Transition(InferenceProviderState.LoadingModel, "Verifying model readiness on remote inference endpoint.");

        var baseUri = new Uri(EnsureTrailingSlash(settings.Endpoint));
        var modelsUri = new Uri(baseUri, "v1/models");

        using var request = new HttpRequestMessage(HttpMethod.Get, modelsUri);
        AttachOptionalApiKey(request, settings.ApiKey);

        var client = _httpClientFactory.CreateClient(HttpClientName);

        using var healthTimeoutSource = new CancellationTokenSource(
            TimeSpan.FromSeconds(Math.Clamp(settings.HealthCheckTimeoutSeconds, 1, 120)));
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            healthTimeoutSource.Token);

        try
        {
            using var response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                linkedSource.Token);

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                _logger.LogWarning(
                    "Inference warm-up probe returned non-success status {StatusCode}.",
                    statusCode);

                if (IsTerminatedOrUnavailableTunnelStatus(response.StatusCode))
                {
                    return Transition(
                        InferenceProviderState.Unavailable,
                        $"Remote inference endpoint returned HTTP {statusCode}. The temporary runtime session may have ended; start a new session manually and update Inference:Endpoint if needed.");
                }

                return Transition(
                    InferenceProviderState.Failed,
                    $"Inference endpoint returned HTTP {statusCode} during warm-up.");
            }

            var (body, exceeded) = await ReadBoundedResponseAsync(
                response,
                settings.MaxResponseBytes,
                linkedSource.Token);

            if (exceeded)
            {
                return Transition(
                    InferenceProviderState.Failed,
                    "Inference warm-up response exceeded configured size limit.");
            }

            var readiness = EvaluateModelsPayload(body);
            if (readiness == ModelsPayloadState.Malformed)
            {
                return Transition(
                    InferenceProviderState.Failed,
                    "Inference endpoint returned a malformed model readiness response.");
            }

            if (readiness == ModelsPayloadState.Empty)
            {
                return Transition(
                    InferenceProviderState.Unavailable,
                    "Remote inference endpoint responded, but no loaded models were reported as ready.");
            }

            _logger.LogInformation("Inference provider warm-up succeeded for model {ModelId}.", settings.ModelId);
            return Transition(InferenceProviderState.Ready, "Inference provider is ready.");
        }
        catch (OperationCanceledException) when (healthTimeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Inference readiness probe timed out after {TimeoutSeconds} second(s).",
                settings.HealthCheckTimeoutSeconds);

            return Transition(
                InferenceProviderState.Failed,
                $"Remote inference readiness check timed out after {settings.HealthCheckTimeoutSeconds} second(s).");
        }
        catch (OperationCanceledException)
        {
            Transition(InferenceProviderState.Failed, "Inference warm-up was canceled or timed out.");
            throw;
        }
        catch (HttpRequestException)
        {
            _logger.LogWarning("Remote inference endpoint is currently unreachable during warm-up.");
            return Transition(
                InferenceProviderState.Unavailable,
                "Remote inference endpoint is unreachable or the temporary runtime session has ended. Start a new session manually and update Inference:Endpoint if needed.");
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

        var settings = _optionsAccessor();
        SyncEndpointChange(settings);

        if (string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            Transition(InferenceProviderState.Unavailable, "Remote inference endpoint is not configured.");
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Unavailable,
                "Remote inference endpoint is not configured.");
        }

        var baseUri = new Uri(EnsureTrailingSlash(settings.Endpoint));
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

        var client = _httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var response = await client.SendAsync(
                httpRequest,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                _logger.LogWarning(
                    "Inference generation request failed with HTTP status {StatusCode}.",
                    statusCode);

                if (IsTerminatedOrUnavailableTunnelStatus(response.StatusCode))
                {
                    Transition(
                        InferenceProviderState.Unavailable,
                        $"Remote inference endpoint returned HTTP {statusCode}. The temporary runtime session may have ended; start a new session manually and update Inference:Endpoint if needed.");

                    return StructuredGenerationResult.Failure(
                        InferenceErrorKind.Unavailable,
                        $"Remote inference endpoint is unavailable (HTTP {statusCode}).");
                }

                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ProviderFailure,
                    $"Inference provider returned HTTP {statusCode}.");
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
            _logger.LogWarning("Inference endpoint could not be reached during generation.");
            Transition(
                InferenceProviderState.Unavailable,
                "Remote inference endpoint is unreachable or the temporary runtime session has ended. Start a new session manually and update Inference:Endpoint if needed.");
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
        var settings = _optionsAccessor();
        lock (_stateLock)
        {
            return new InferenceProviderStatus(
                ProviderName,
                _state,
                settings.ModelId,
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
        var settings = _optionsAccessor();
        lock (_stateLock)
        {
            _state = nextState;
            _lastTransitionAtUtc = _timeProvider.GetUtcNow();
            _safeMessage = safeMessage;

            return new InferenceProviderStatus(
                ProviderName,
                _state,
                settings.ModelId,
                Capabilities,
                _lastTransitionAtUtc,
                _safeMessage);
        }
    }

    /// <summary>
    /// Detects when the configured endpoint has changed (for example after manually starting a new Colab session)
    /// and resets stale availability state to <see cref="InferenceProviderState.Stopped"/>.
    /// </summary>
    /// <param name="settings">The latest inference options snapshot.</param>
    private void SyncEndpointChange(InferenceOptions settings)
    {
        var currentEndpoint = NormalizeEndpoint(settings.Endpoint);
        lock (_stateLock)
        {
            if (string.Equals(_lastObservedEndpoint, currentEndpoint, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastObservedEndpoint = currentEndpoint;
            _state = string.IsNullOrWhiteSpace(currentEndpoint)
                ? InferenceProviderState.Unavailable
                : InferenceProviderState.Stopped;
            _lastTransitionAtUtc = _timeProvider.GetUtcNow();
            _safeMessage = string.IsNullOrWhiteSpace(currentEndpoint)
                ? "Remote inference endpoint is not configured."
                : "Remote inference endpoint configuration updated; warm-up required to verify readiness.";
        }
    }

    /// <summary>
    /// Determines whether an HTTP status code indicates a terminated temporary tunnel or unavailable backend runtime.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by the endpoint or tunnel.</param>
    /// <returns><see langword="true"/> when the status indicates an unavailable or terminated tunnel/runtime.</returns>
    private static bool IsTerminatedOrUnavailableTunnelStatus(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return statusCode is HttpStatusCode.ServiceUnavailable || code == 530;
    }

    /// <summary>
    /// Normalizes an endpoint string for change comparison.
    /// </summary>
    /// <param name="endpoint">The raw endpoint string.</param>
    /// <returns>The trimmed endpoint or <see langword="null"/> when empty.</returns>
    private static string? NormalizeEndpoint(string? endpoint)
    {
        return string.IsNullOrWhiteSpace(endpoint) ? null : endpoint.Trim();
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
    /// Evaluates a <c>/v1/models</c> response body to distinguish ready models, empty model lists, and malformed JSON.
    /// </summary>
    /// <param name="json">The raw JSON response text.</param>
    /// <returns>A <see cref="ModelsPayloadState"/> indicating whether at least one model is ready.</returns>
    private static ModelsPayloadState EvaluateModelsPayload(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ModelsPayloadState.Malformed;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Array)
            {
                return ModelsPayloadState.Malformed;
            }

            return data.GetArrayLength() > 0
                ? ModelsPayloadState.Ready
                : ModelsPayloadState.Empty;
        }
        catch (JsonException)
        {
            return ModelsPayloadState.Malformed;
        }
    }

    /// <summary>
    /// Represents the validation outcome of an OpenAI-compatible <c>/v1/models</c> readiness payload.
    /// </summary>
    private enum ModelsPayloadState
    {
        /// <summary>
        /// The payload was not valid JSON or lacked a <c>data</c> array.
        /// </summary>
        Malformed = 0,

        /// <summary>
        /// The payload was valid JSON, but reported zero loaded models.
        /// </summary>
        Empty = 1,

        /// <summary>
        /// The payload was valid JSON and reported at least one loaded model.
        /// </summary>
        Ready = 2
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
