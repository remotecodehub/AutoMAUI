using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// Performs bounded, authenticated readiness verification (<c>GET /v1/models</c> and a real <c>POST /v1/chat/completions</c>
/// generation smoke test) against provisioned inference endpoints without logging or exposing secrets.
/// </summary>
/// <param name="httpClientFactory">Named HTTP client factory for health check calls.</param>
/// <param name="options">Configured provisioning options.</param>
/// <param name="timeProvider">UTC time provider.</param>
internal sealed class HttpInferenceEndpointHealthChecker(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ProvisioningOptions> options,
    TimeProvider timeProvider) : IInferenceEndpointHealthChecker
{
    /// <summary>
    /// Named HTTP client identifier for inference endpoint health checks.
    /// </summary>
    internal const string HttpClientName = "AutoMauiInferenceHealthClient";

    /// <summary>
    /// Evaluates endpoint availability, authentication, model identification, tunnel connectivity,
    /// and a bounded generation smoke test for a single inference instance.
    /// </summary>
    public async Task<InferenceInstanceHealthReport> CheckInstanceAsync(
        ProvisioningOperation operation,
        string? notebookStatusOverride = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var settings = options.CurrentValue;
        var notebookStatus = notebookStatusOverride ?? operation.NotebookExecutionStatus;
        var tunnelBase = operation.TunnelMode == TunnelMode.None ? "Direct" : "Disconnected";

        if (string.IsNullOrWhiteSpace(operation.InferenceEndpoint))
        {
            return new InferenceInstanceHealthReport(
                operation.Id,
                operation.Provider,
                operation.ProviderResourceId,
                operation.RequestedGpuType,
                operation.ModelRepoId,
                operation.ModelFilename,
                notebookStatus,
                ModelAvailable: false,
                RuntimeStatus: operation.State.ToString(),
                EndpointAvailable: false,
                TunnelStatus: tunnelBase,
                AuthenticationStatus: "NotChecked",
                ModelsEndpointSucceeded: false,
                IdentifiedModelId: null,
                SmokeTestSucceeded: false,
                LatencyMilliseconds: null,
                LastSuccessfulCheckAtUtc: operation.LastHealthCheckAtUtc,
                LastFailureDetails: "Inference endpoint URL has not been discovered yet.",
                OperationalState: operation.State);
        }

        var apiKey = operation.Provider == ComputeProviderKind.GoogleColab && !string.IsNullOrWhiteSpace(settings.Colab.ApiKey)
            ? settings.Colab.ApiKey
            : settings.InferenceApiKey;

        var client = httpClientFactory.CreateClient(HttpClientName);
        var baseUrl = operation.InferenceEndpoint.TrimEnd('/');
        var stopwatch = Stopwatch.StartNew();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.HealthCheckTimeoutSeconds));

        try
        {
            // 1. Authenticated GET /v1/models check.
            using var modelsReq = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/v1/models");
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                modelsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }

            using var modelsResp = await client.SendAsync(modelsReq, timeoutCts.Token);
            if (modelsResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                stopwatch.Stop();
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: true,
                    tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                    authStatus: "Unauthorized",
                    modelsSucceeded: false, identifiedModel: null,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: $"Inference endpoint rejected Bearer authentication (HTTP {(int)modelsResp.StatusCode}).");
            }

            if ((int)modelsResp.StatusCode is 530 or 503 && operation.TunnelMode != TunnelMode.None)
            {
                stopwatch.Stop();
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: false,
                    tunnelStatus: "Unavailable",
                    authStatus: "NotChecked",
                    modelsSucceeded: false, identifiedModel: null,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: $"Cloudflare Tunnel returned HTTP {(int)modelsResp.StatusCode}; tunnel or origin runtime is unavailable.");
            }

            if (!modelsResp.IsSuccessStatusCode)
            {
                stopwatch.Stop();
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: true,
                    tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                    authStatus: string.IsNullOrWhiteSpace(apiKey) ? "NotRequired" : "Valid",
                    modelsSucceeded: false, identifiedModel: null,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: $"/v1/models returned HTTP {(int)modelsResp.StatusCode}.");
            }

            var modelsBody = await modelsResp.Content.ReadAsStringAsync(timeoutCts.Token);
            var identifiedModel = ExtractFirstModelId(modelsBody);
            if (string.IsNullOrWhiteSpace(identifiedModel))
            {
                stopwatch.Stop();
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: true,
                    tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                    authStatus: string.IsNullOrWhiteSpace(apiKey) ? "NotRequired" : "Valid",
                    modelsSucceeded: true, identifiedModel: null,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: "/v1/models succeeded but reported no loaded models.");
            }

            // 2. Real bounded generation smoke test via POST /v1/chat/completions.
            var smokePayload = new
            {
                model = identifiedModel,
                messages = new[]
                {
                    new { role = "user", content = "Reply with OK." }
                },
                max_tokens = 4,
                temperature = 0.0
            };

            using var chatReq = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/chat/completions")
            {
                Content = new StringContent(JsonSerializer.Serialize(smokePayload), Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                chatReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }

            using var chatResp = await client.SendAsync(chatReq, timeoutCts.Token);
            stopwatch.Stop();

            if (!chatResp.IsSuccessStatusCode)
            {
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: true,
                    tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                    authStatus: string.IsNullOrWhiteSpace(apiKey) ? "NotRequired" : "Valid",
                    modelsSucceeded: true, identifiedModel: identifiedModel,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: $"Inference smoke test (/v1/chat/completions) failed with HTTP {(int)chatResp.StatusCode}.");
            }

            var chatBody = await chatResp.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!HasGeneratedChoiceContent(chatBody))
            {
                return BuildFailureReport(
                    operation, notebookStatus, endpointAvailable: true,
                    tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                    authStatus: string.IsNullOrWhiteSpace(apiKey) ? "NotRequired" : "Valid",
                    modelsSucceeded: true, identifiedModel: identifiedModel,
                    latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                    failure: "Inference smoke test returned an empty or malformed chat completion payload.");
            }

            var checkedAt = timeProvider.GetUtcNow();
            return new InferenceInstanceHealthReport(
                operation.Id,
                operation.Provider,
                operation.ProviderResourceId,
                operation.RequestedGpuType,
                operation.ModelRepoId,
                operation.ModelFilename,
                notebookStatus,
                ModelAvailable: true,
                RuntimeStatus: "Ready",
                EndpointAvailable: true,
                TunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Connected",
                AuthenticationStatus: string.IsNullOrWhiteSpace(apiKey) ? "NotRequired" : "Valid",
                ModelsEndpointSucceeded: true,
                IdentifiedModelId: identifiedModel,
                SmokeTestSucceeded: true,
                LatencyMilliseconds: Math.Round(stopwatch.Elapsed.TotalMilliseconds, 2),
                LastSuccessfulCheckAtUtc: checkedAt,
                LastFailureDetails: null,
                OperationalState: ProvisioningLifecycleState.Ready);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return BuildFailureReport(
                operation, notebookStatus, endpointAvailable: false,
                tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Direct" : "Timeout",
                authStatus: "NotChecked",
                modelsSucceeded: false, identifiedModel: null,
                latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                failure: $"Inference health check timed out after {settings.HealthCheckTimeoutSeconds}s.");
        }
        catch (HttpRequestException)
        {
            stopwatch.Stop();
            return BuildFailureReport(
                operation, notebookStatus, endpointAvailable: false,
                tunnelStatus: operation.TunnelMode == TunnelMode.None ? "Unreachable" : "Disconnected",
                authStatus: "NotChecked",
                modelsSucceeded: false, identifiedModel: null,
                latencyMs: stopwatch.Elapsed.TotalMilliseconds,
                failure: "Inference endpoint could not be reached over HTTP.");
        }
    }

    /// <summary>
    /// Extracts the first model identifier from an OpenAI-compatible <c>/v1/models</c> payload.
    /// </summary>
    private static string? ExtractFirstModelId(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Array &&
                data.GetArrayLength() > 0 &&
                data[0].TryGetProperty("id", out var idEl) &&
                idEl.ValueKind == JsonValueKind.String)
            {
                return idEl.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Verifies that an OpenAI-compatible <c>/v1/chat/completions</c> response contains non-empty assistant content.
    /// </summary>
    private static bool HasGeneratedChoiceContent(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
                choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0)
            {
                return false;
            }

            var first = choices[0];
            if (first.TryGetProperty("message", out var msg) &&
                msg.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(content.GetString()))
            {
                return true;
            }

            return first.TryGetProperty("text", out var text) &&
                   text.ValueKind == JsonValueKind.String &&
                   !string.IsNullOrWhiteSpace(text.GetString());
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Builds a consistent unhealthy <see cref="InferenceInstanceHealthReport"/>.
    /// </summary>
    private static InferenceInstanceHealthReport BuildFailureReport(
        ProvisioningOperation operation,
        string? notebookStatus,
        bool endpointAvailable,
        string tunnelStatus,
        string authStatus,
        bool modelsSucceeded,
        string? identifiedModel,
        double latencyMs,
        string failure)
    {
        return new InferenceInstanceHealthReport(
            operation.Id,
            operation.Provider,
            operation.ProviderResourceId,
            operation.RequestedGpuType,
            operation.ModelRepoId,
            operation.ModelFilename,
            notebookStatus,
            ModelAvailable: !string.IsNullOrWhiteSpace(identifiedModel),
            RuntimeStatus: "Unhealthy",
            EndpointAvailable: endpointAvailable,
            TunnelStatus: tunnelStatus,
            AuthenticationStatus: authStatus,
            ModelsEndpointSucceeded: modelsSucceeded,
            IdentifiedModelId: identifiedModel,
            SmokeTestSucceeded: false,
            LatencyMilliseconds: Math.Round(latencyMs, 2),
            LastSuccessfulCheckAtUtc: operation.LastHealthCheckAtUtc,
            LastFailureDetails: failure,
            OperationalState: ProvisioningLifecycleState.Unhealthy);
    }
}
