using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Inference;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference.SelfHosted;

/// <summary>
/// First-class <see cref="IInferenceProvider"/> targeting a user-configured, self-hosted OpenAI-compatible
/// inference server (llama.cpp, vLLM, LM Studio, or Ollama OpenAI API).
/// Reuses the shared <c>AutoMAUI.InferenceHttp</c> client (<c>AllowAutoRedirect = false</c>), resolves credentials
/// dynamically from the encrypted <see cref="ISecretStore"/>, and re-validates SSRF destination rules on every call.
/// </summary>
internal sealed class SelfHostedInferenceProvider(
    IHttpClientFactory httpClientFactory,
    IServiceScopeFactory scopeFactory,
    ISelfHostedEndpointValidator endpointValidator,
    IOptionsMonitor<InferenceOptions> inferenceOptions,
    TimeProvider timeProvider,
    ILogger<SelfHostedInferenceProvider> logger) : IInferenceProvider
{
    /// <summary>Logical provider name reported by <see cref="IInferenceProvider.ProviderName"/>.</summary>
    public const string LogicalProviderName = "SelfHosted";

    /// <summary>Synchronization lock protecting cached lifecycle status.</summary>
    private readonly Lock _stateLock = new();

    /// <summary>Last observed lifecycle state.</summary>
    private InferenceProviderState _state = InferenceProviderState.Stopped;

    /// <summary>Timestamp of last lifecycle state transition.</summary>
    private DateTimeOffset? _lastTransitionAtUtc = timeProvider.GetUtcNow();

    /// <summary>Last safe diagnostic message.</summary>
    private string? _safeMessage = "Self-hosted inference provider is idle.";

    /// <inheritdoc />
    public string ProviderName => LogicalProviderName;

    /// <inheritdoc />
    public InferenceProviderCapabilities Capabilities => new(
        SupportsStructuredJson: true,
        SupportsWarmUp: true,
        SupportsStatusCheck: true);

    /// <inheritdoc />
    public async Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var active = await GetActiveProfileAsync(cancellationToken);
        if (active is null)
        {
            return new InferenceProviderStatus(
                ProviderName,
                InferenceProviderState.Unavailable,
                null,
                Capabilities,
                timeProvider.GetUtcNow(),
                "No self-hosted inference profile is currently connected.");
        }

        lock (_stateLock)
        {
            var effectiveState = _state == InferenceProviderState.Stopped && active.Status == SelfHostedProfileStatus.Connected
                ? InferenceProviderState.Ready
                : _state;
            var message = _state == InferenceProviderState.Stopped && active.Status == SelfHostedProfileStatus.Connected
                ? $"Connected to self-hosted profile '{active.Name}' ({active.BackendKind})."
                : _safeMessage;

            return new InferenceProviderStatus(
                ProviderName,
                effectiveState,
                active.DiscoveredModelId,
                Capabilities,
                _lastTransitionAtUtc,
                message);
        }
    }

    /// <inheritdoc />
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        var active = await GetActiveProfileAsync(cancellationToken);
        if (active is null)
        {
            return Transition(InferenceProviderState.Unavailable, null, "No self-hosted inference profile is currently connected.");
        }

        if (string.IsNullOrWhiteSpace(active.DiscoveredModelId))
        {
            return Transition(InferenceProviderState.Failed, null, $"Self-hosted profile '{active.Name}' has no discovered model. Re-validate the profile.");
        }

        Transition(InferenceProviderState.Starting, active.DiscoveredModelId, $"Connecting to self-hosted profile '{active.Name}'.");
        Transition(InferenceProviderState.LoadingModel, active.DiscoveredModelId, $"Verifying model '{active.DiscoveredModelId}' on '{active.Name}'.");

        var destCheck = await endpointValidator.ValidateDestinationAsync(active.BaseUrl, active.AllowPrivateNetwork, cancellationToken);
        if (!destCheck.IsAllowed || destCheck.ValidatedUri is null)
        {
            return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, destCheck.SafeErrorMessage ?? "Self-hosted endpoint destination was blocked by SSRF policy.");
        }

        var (apiKey, secretError) = await ResolveProfileApiKeyAsync(active, cancellationToken);
        if (secretError is not null)
        {
            return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, secretError);
        }

        var settings = inferenceOptions.CurrentValue;
        var modelsUri = BuildModelsUri(destCheck.ValidatedUri);
        using var request = new HttpRequestMessage(HttpMethod.Get, modelsUri);
        AttachOptionalBearer(request, apiKey);

        var client = httpClientFactory.CreateClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName);
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(settings.HealthCheckTimeoutSeconds, 1, 120)));
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token);
            if (IsRedirectStatus(response.StatusCode))
            {
                return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, "Self-hosted endpoint attempted an HTTP redirect, which is blocked by SSRF policy.");
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, $"Self-hosted endpoint rejected authentication (HTTP {(int)response.StatusCode}).");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Transition(InferenceProviderState.Unavailable, active.DiscoveredModelId, $"Self-hosted endpoint returned HTTP {(int)response.StatusCode} during warm-up.");
            }

            var (body, exceeded) = await ReadBoundedAsync(response, settings.MaxResponseBytes, linkedCts.Token);
            if (exceeded)
            {
                return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, "Self-hosted /models response exceeded configured byte limit.");
            }

            if (!TryExtractUsableModelIds(body, out var models))
            {
                return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, "Self-hosted endpoint returned a malformed /models payload.");
            }

            if (models.Count != 1)
            {
                return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, $"Self-hosted endpoint reported {models.Count} model(s); AutoMAUI requires exactly one usable model.");
            }

            return Transition(InferenceProviderState.Ready, models[0], $"Self-hosted profile '{active.Name}' is ready (model: {models[0]}).");
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Transition(InferenceProviderState.Failed, active.DiscoveredModelId, $"Self-hosted readiness probe timed out after {settings.HealthCheckTimeoutSeconds}s.");
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Self-hosted profile '{ProfileName}' is unreachable during warm-up.", active.Name);
            return Transition(InferenceProviderState.Unavailable, active.DiscoveredModelId, $"Self-hosted profile '{active.Name}' is currently unreachable.");
        }
    }

    /// <inheritdoc />
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var active = await GetActiveProfileAsync(cancellationToken);
        if (active is null)
        {
            Transition(InferenceProviderState.Unavailable, null, "No self-hosted inference profile is currently connected.");
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Unavailable,
                "No self-hosted inference profile is currently connected.");
        }

        if (string.IsNullOrWhiteSpace(active.DiscoveredModelId))
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ProviderFailure,
                $"Self-hosted profile '{active.Name}' does not have a validated discovered model. Re-validate the profile before running inference.");
        }

        // Re-validate destination on every inference call to prevent DNS rebinding or post-validation destination drift.
        var destCheck = await endpointValidator.ValidateDestinationAsync(active.BaseUrl, active.AllowPrivateNetwork, cancellationToken);
        if (!destCheck.IsAllowed || destCheck.ValidatedUri is null)
        {
            Transition(InferenceProviderState.Failed, active.DiscoveredModelId, destCheck.SafeErrorMessage);
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ProviderFailure,
                destCheck.SafeErrorMessage ?? "Self-hosted destination blocked by SSRF policy.");
        }

        var (apiKey, secretError) = await ResolveProfileApiKeyAsync(active, cancellationToken);
        if (secretError is not null)
        {
            Transition(InferenceProviderState.Failed, active.DiscoveredModelId, secretError);
            return StructuredGenerationResult.Failure(InferenceErrorKind.ProviderFailure, secretError);
        }

        var settings = inferenceOptions.CurrentValue;
        var completionsUri = BuildCompletionsUri(destCheck.ValidatedUri);

        var payload = new
        {
            model = active.DiscoveredModelId,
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
        AttachOptionalBearer(httpRequest, apiKey);

        var client = httpClientFactory.CreateClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName);

        try
        {
            using var response = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (IsRedirectStatus(response.StatusCode))
            {
                Transition(InferenceProviderState.Failed, active.DiscoveredModelId, "Self-hosted endpoint attempted an HTTP redirect, which is blocked by SSRF policy.");
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ProviderFailure,
                    "Self-hosted endpoint attempted an HTTP redirect, which is blocked by SSRF policy.");
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                Transition(InferenceProviderState.Failed, active.DiscoveredModelId, $"Self-hosted endpoint rejected authentication (HTTP {(int)response.StatusCode}).");
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ProviderFailure,
                    $"Self-hosted endpoint rejected authentication (HTTP {(int)response.StatusCode}). Update or replace the profile API key.");
            }

            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                logger.LogWarning("Self-hosted inference generation failed for profile '{ProfileName}' with HTTP {StatusCode}.", active.Name, statusCode);
                if (response.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout)
                {
                    Transition(InferenceProviderState.Unavailable, active.DiscoveredModelId, $"Self-hosted endpoint returned HTTP {statusCode}.");
                    return StructuredGenerationResult.Failure(InferenceErrorKind.Unavailable, $"Self-hosted endpoint is unavailable (HTTP {statusCode}).");
                }

                return StructuredGenerationResult.Failure(InferenceErrorKind.ProviderFailure, $"Self-hosted inference provider returned HTTP {statusCode}.");
            }

            var (responseText, exceeded) = await ReadBoundedAsync(response, settings.MaxResponseBytes, cancellationToken);
            if (exceeded)
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.ResponseTooLarge,
                    $"Self-hosted inference response exceeded the maximum allowed size of {settings.MaxResponseBytes} bytes.");
            }

            if (!TryExtractCompletionContent(responseText, out var content, out var responseModel))
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.InvalidResponse,
                    "Self-hosted inference provider returned a malformed OpenAI-compatible completion payload.");
            }

            Transition(InferenceProviderState.Ready, active.DiscoveredModelId, $"Self-hosted profile '{active.Name}' is ready.");
            return StructuredGenerationResult.Success(content!, responseModel ?? active.DiscoveredModelId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Self-hosted endpoint for profile '{ProfileName}' could not be reached during generation.", active.Name);
            Transition(InferenceProviderState.Unavailable, active.DiscoveredModelId, $"Self-hosted profile '{active.Name}' is currently unreachable.");
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Unavailable,
                $"Self-hosted inference endpoint '{active.Name}' is currently unreachable.");
        }
    }

    /// <summary>Resets cached status when switching active profiles.</summary>
    internal void ResetCachedState(string? message = null)
    {
        lock (_stateLock)
        {
            _state = InferenceProviderState.Stopped;
            _lastTransitionAtUtc = timeProvider.GetUtcNow();
            _safeMessage = message ?? "Self-hosted inference provider state updated.";
        }
    }

    /// <summary>Builds the OpenAI-compatible <c>/models</c> URI without duplicating <c>/v1</c>.</summary>
    internal static Uri BuildModelsUri(Uri baseUri)
    {
        var raw = baseUri.AbsoluteUri.TrimEnd('/');
        return raw.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? new Uri($"{raw}/models", UriKind.Absolute)
            : new Uri($"{raw}/v1/models", UriKind.Absolute);
    }

    /// <summary>Builds the OpenAI-compatible <c>/chat/completions</c> URI without duplicating <c>/v1</c>.</summary>
    internal static Uri BuildCompletionsUri(Uri baseUri)
    {
        var raw = baseUri.AbsoluteUri.TrimEnd('/');
        return raw.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? new Uri($"{raw}/chat/completions", UriKind.Absolute)
            : new Uri($"{raw}/v1/chat/completions", UriKind.Absolute);
    }

    /// <summary>Parses usable model identifiers from an OpenAI-compatible <c>/models</c> JSON payload.</summary>
    internal static bool TryExtractUsableModelIds(string json, out IReadOnlyList<string> modelIds)
    {
        modelIds = [];
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var list = new List<string>();
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object &&
                    item.TryGetProperty("id", out var idProp) &&
                    idProp.ValueKind == JsonValueKind.String)
                {
                    var id = idProp.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        list.Add(id);
                    }
                }
            }

            modelIds = list.Distinct(StringComparer.Ordinal).ToArray();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Returns <see langword="true"/> for HTTP 3xx redirect status codes.</summary>
    internal static bool IsRedirectStatus(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return code is >= 300 and <= 399;
    }

    /// <summary>Reads a bounded UTF-8 HTTP response body.</summary>
    internal static async Task<(string Content, bool ExceededLimit)> ReadBoundedAsync(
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

    /// <summary>Attaches an optional Bearer authorization header without logging the credential.</summary>
    internal static void AttachOptionalBearer(HttpRequestMessage request, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }
    }

    /// <summary>Loads the currently active self-hosted profile from scoped persistence.</summary>
    private async Task<SelfHostedInferenceProfile?> GetActiveProfileAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<ISelfHostedProfileRepository>();
        return await repo.GetActiveAsync(cancellationToken);
    }

    /// <summary>Dynamically resolves the encrypted API key for the given profile from <see cref="ISecretStore"/>.</summary>
    private async Task<(string? ApiKey, string? Error)> ResolveProfileApiKeyAsync(
        SelfHostedInferenceProfile profile,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(profile.SecretReference))
        {
            return profile.RequiresApiKey
                ? (null, $"Self-hosted profile '{profile.Name}' requires an API key, but no secret reference is configured.")
                : (null, null);
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var secretStore = scope.ServiceProvider.GetRequiredService<ISecretStore>();
        var secretValue = await secretStore.GetValueAsync(profile.SecretReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(secretValue) && profile.RequiresApiKey)
        {
            return (null, $"Encrypted API key for self-hosted profile '{profile.Name}' could not be resolved from the Secret Store.");
        }

        return (secretValue, null);
    }

    /// <summary>Updates internal lifecycle state safely.</summary>
    private InferenceProviderStatus Transition(InferenceProviderState nextState, string? modelId, string? safeMessage)
    {
        lock (_stateLock)
        {
            _state = nextState;
            _lastTransitionAtUtc = timeProvider.GetUtcNow();
            _safeMessage = safeMessage;
            return new InferenceProviderStatus(ProviderName, _state, modelId, Capabilities, _lastTransitionAtUtc, _safeMessage);
        }
    }

    /// <summary>Extracts <c>choices[0].message.content</c> from an OpenAI-compatible chat completion response.</summary>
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
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (root.TryGetProperty("model", out var modelProp) && modelProp.ValueKind == JsonValueKind.String)
            {
                model = modelProp.GetString();
            }

            if (!root.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return false;
            }

            var first = choices[0];
            if (first.ValueKind != JsonValueKind.Object ||
                !first.TryGetProperty("message", out var msg) ||
                msg.ValueKind != JsonValueKind.Object ||
                !msg.TryGetProperty("content", out var contentProp) ||
                contentProp.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            content = contentProp.GetString();
            return !string.IsNullOrWhiteSpace(content);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
