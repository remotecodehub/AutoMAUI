using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// External Docker-based GPU compute provider integrating with the official RunPod REST API v1
/// to deploy the portable AutoMAUI inference container (<c>AUTOMAI_CONTAINER_ROLE=inference</c>).
/// </summary>
/// <param name="httpClientFactory">Named HTTP client factory for provider API calls.</param>
/// <param name="options">Configured provisioning options.</param>
/// <param name="scopeFactory">Optional scope factory for dynamic per-profile secret resolution on status/termination calls.</param>
internal sealed class RunPodComputeProvider(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ProvisioningOptions> options,
    IServiceScopeFactory? scopeFactory = null) : IComputeProvider
{
    /// <summary>
    /// Named HTTP client identifier for RunPod API calls.
    /// </summary>
    internal const string HttpClientName = "AutoMauiRunPodClient";

    /// <summary>
    /// Gets the provider kind (<see cref="ComputeProviderKind.RunPod"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.RunPod;

    /// <summary>
    /// Provisions a RunPod GPU pod running the portable AutoMAUI inference Docker image.
    /// </summary>
    public async Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.CurrentValue;
        var runpod = settings.RunPod;
        var effectiveApiKey = !string.IsNullOrWhiteSpace(request.ResolvedProfileSecret)
            ? request.ResolvedProfileSecret
            : runpod.ApiKey;
        if (string.IsNullOrWhiteSpace(effectiveApiKey))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_AUTH_MISSING",
                SafeErrorMessage: "RunPod API key (RUNPOD_API_KEY) is not configured.");
        }

        var containerEnv = BuildInferenceEnvironment(request, settings, out var tunnelPublicEndpoint, out var tunnelError);
        if (tunnelError is not null)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "TUNNEL_CONFIG_INVALID",
                SafeErrorMessage: tunnelError);
        }

        var payload = new
        {
            name = $"automaui-inf-{request.OperationId:N}"[..24],
            imageName = request.DockerImage,
            gpuTypeIds = new[] { string.IsNullOrWhiteSpace(request.GpuType) ? runpod.DefaultGpuTypeId : request.GpuType },
            gpuCount = Math.Max(1, request.GpuCount),
            containerDiskInGb = runpod.DefaultContainerDiskInGb,
            volumeInGb = runpod.DefaultVolumeInGb,
            volumeMountPath = "/models",
            ports = new[] { "8080/http" },
            env = containerEnv
        };

        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = $"{runpod.ApiBaseUrl.TrimEnd('/')}/pods";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveApiKey.Trim());

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.ProviderApiTimeoutSeconds));

            using var response = await client.SendAsync(httpRequest, timeoutCts.Token);
            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);

            if (!response.IsSuccessStatusCode)
            {
                return MapHttpFailure(response.StatusCode, body, "RunPod");
            }

            using var doc = JsonDocument.Parse(body);
            var podId = doc.RootElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(podId))
            {
                return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                    ErrorCode: "PROVIDER_INVALID_RESPONSE",
                    SafeErrorMessage: "RunPod API did not return a pod identifier.");
            }

            var endpoint = tunnelPublicEndpoint
                ?? (request.TunnelMode == TunnelMode.None ? $"https://{podId}-8080.proxy.runpod.net" : null);

            return new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: ProvisioningLifecycleState.Starting,
                ProviderResourceId: podId,
                InferenceEndpoint: endpoint,
                TunnelEndpoint: tunnelPublicEndpoint);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_TIMEOUT",
                SafeErrorMessage: "RunPod provisioning request timed out.");
        }
    }

    /// <summary>
    /// Retrieves current pod status and proxy endpoint from RunPod.
    /// </summary>
    public async Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var settings = options.CurrentValue;
        var runpod = settings.RunPod;
        var effectiveApiKey = await ResolveOperationApiKeyAsync(operation, runpod, cancellationToken);
        if (string.IsNullOrWhiteSpace(effectiveApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: "RunPod API key or pod ID is missing.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = $"{runpod.ApiBaseUrl.TrimEnd('/')}/pods/{Uri.EscapeDataString(operation.ProviderResourceId)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: $"RunPod status query returned HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var desiredStatus = doc.RootElement.TryGetProperty("desiredStatus", out var ds) ? ds.GetString() : null;
        var state = desiredStatus?.ToUpperInvariant() switch
        {
            "RUNNING" => ProvisioningLifecycleState.Ready,
            "EXITED" or "TERMINATED" => ProvisioningLifecycleState.Terminated,
            _ => ProvisioningLifecycleState.Starting
        };

        var endpoint = operation.InferenceEndpoint
            ?? (operation.TunnelMode == TunnelMode.None ? $"https://{operation.ProviderResourceId}-8080.proxy.runpod.net" : null);

        return new ComputeInstanceStatusResult(true, state, endpoint, operation.TunnelEndpoint,
            SafeDiagnosticMessage: $"RunPod pod '{operation.ProviderResourceId}' status: {desiredStatus ?? "Unknown"}.");
    }

    /// <summary>
    /// Refreshes RunPod pod endpoint information.
    /// </summary>
    public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        return GetStatusAsync(operation, cancellationToken);
    }

    /// <summary>
    /// Terminates a RunPod pod via <c>DELETE /pods/{id}</c>.
    /// </summary>
    public async Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        var runpod = options.CurrentValue.RunPod;
        var effectiveApiKey = await ResolveOperationApiKeyAsync(operation, runpod, cancellationToken);
        if (string.IsNullOrWhiteSpace(effectiveApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return false;
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = $"{runpod.ApiBaseUrl.TrimEnd('/')}/pods/{Uri.EscapeDataString(operation.ProviderResourceId)}";
        using var req = new HttpRequestMessage(HttpMethod.Delete, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", effectiveApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
    }

    /// <summary>
    /// Dynamically resolves the RunPod API key bound to <paramref name="operation"/>'s provider profile,
    /// without falling back to the global key when a profile is bound.
    /// </summary>
    private async Task<string?> ResolveOperationApiKeyAsync(
        ProvisioningOperation operation,
        ProvisioningOptions.RunPodProviderSettings runpod,
        CancellationToken cancellationToken)
    {
        if (!operation.ProviderProfileId.HasValue)
        {
            return runpod.ApiKey;
        }

        if (scopeFactory is null)
        {
            return null;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var profileRepo = scope.ServiceProvider.GetService<IProviderProfileRepository>();
        var secretResolver = scope.ServiceProvider.GetService<ISecretReferenceResolver>();
        if (profileRepo is null || secretResolver is null)
        {
            return null;
        }

        var profile = await profileRepo.GetByIdAsync(operation.ProviderProfileId.Value, cancellationToken);
        if (profile is null || !profile.IsEnabled)
        {
            return null;
        }

        return await secretResolver.ResolveAsync(profile.SecretReference, cancellationToken);
    }

    /// <summary>
    /// Builds the portable <c>AUTOMAI_CONTAINER_ROLE=inference</c> environment dictionary shared across Docker providers.
    /// </summary>
    internal static Dictionary<string, string> BuildInferenceEnvironment(
        ComputeProvisionRequest request,
        ProvisioningOptions settings,
        out string? tunnelPublicEndpoint,
        out string? tunnelError)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AUTOMAI_CONTAINER_ROLE"] = "inference",
            ["AUTOMAI_SERVER_HOST"] = "0.0.0.0",
            ["AUTOMAI_SERVER_PORT"] = "8080",
            ["AUTOMAI_MODELS_DIR"] = "/models",
            ["HF_REPO_ID"] = request.ModelRepoId,
            ["HF_FILENAME"] = request.ModelFilename,
            ["AUTOMAI_CONTEXT_SIZE"] = request.ContextSize.ToString(),
            ["AUTOMAI_GPU_LAYERS"] = request.GpuLayers.ToString()
        };

        if (!string.IsNullOrWhiteSpace(request.ModelRevision))
        {
            env["HF_REVISION"] = request.ModelRevision;
        }

        if (!string.IsNullOrWhiteSpace(settings.HuggingFaceToken))
        {
            env["HF_TOKEN"] = settings.HuggingFaceToken;
        }

        if (!string.IsNullOrWhiteSpace(settings.InferenceApiKey))
        {
            env["AUTOMAI_INFERENCE_API_KEY"] = settings.InferenceApiKey;
        }

        CloudflareTunnelHelper.TryApplyTunnelEnvironment(
            request.TunnelMode,
            settings.Cloudflare,
            env,
            out tunnelPublicEndpoint,
            out tunnelError);

        return env;
    }

    /// <summary>
    /// Maps provider HTTP error status codes to safe, standardized provisioning error codes.
    /// </summary>
    internal static ComputeProvisionResult MapHttpFailure(HttpStatusCode statusCode, string responseBody, string providerName)
    {
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_AUTH_INVALID",
                SafeErrorMessage: $"{providerName} rejected the configured API credentials (HTTP {(int)statusCode}).");
        }

        if (statusCode == HttpStatusCode.TooManyRequests)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_RATE_LIMITED",
                SafeErrorMessage: $"{providerName} rate limit exceeded (HTTP 429). Retry after a short delay.");
        }

        var lower = (responseBody ?? string.Empty).ToLowerInvariant();
        if (lower.Contains("capacity") || lower.Contains("no available") || lower.Contains("out of stock") || lower.Contains("insufficient"))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_CAPACITY_EXHAUSTED",
                SafeErrorMessage: $"{providerName} currently has no available GPU capacity for the requested configuration.");
        }

        return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
            ErrorCode: "PROVIDER_API_ERROR",
            SafeErrorMessage: $"{providerName} provisioning request failed with HTTP {(int)statusCode}.");
    }
}
