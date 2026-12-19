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
/// External Docker-based GPU compute provider integrating with the official Vast.ai REST API v0
/// for marketplace offer discovery, filtering (GPU/VRAM/price), instance creation, monitoring, and termination.
/// </summary>
/// <param name="httpClientFactory">Named HTTP client factory for Vast.ai API calls.</param>
/// <param name="options">Configured provisioning options.</param>
internal sealed class VastAiComputeProvider(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ProvisioningOptions> options) : IComputeProvider
{
    /// <summary>
    /// Named HTTP client identifier for Vast.ai API calls.
    /// </summary>
    internal const string HttpClientName = "AutoMauiVastAiClient";

    /// <summary>
    /// Gets the provider kind (<see cref="ComputeProviderKind.VastAi"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.VastAi;

    /// <summary>
    /// Discovers a matching Vast.ai GPU offer within VRAM and price constraints and creates a container instance
    /// running the portable AutoMAUI inference Docker image.
    /// </summary>
    public async Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.CurrentValue;
        var vast = settings.VastAi;
        if (string.IsNullOrWhiteSpace(vast.ApiKey))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_AUTH_MISSING",
                SafeErrorMessage: "Vast.ai API key (VASTAI_API_KEY) is not configured.");
        }

        var containerEnv = RunPodComputeProvider.BuildInferenceEnvironment(
            request, settings, out var tunnelPublicEndpoint, out var tunnelError);
        if (tunnelError is not null)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "TUNNEL_CONFIG_INVALID",
                SafeErrorMessage: tunnelError);
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var baseUrl = vast.ApiBaseUrl.TrimEnd('/');
        var maxPrice = request.MaxHourlyPriceUsd ?? vast.MaxHourlyPriceUsd;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.ProviderApiTimeoutSeconds));

            // 1. Discover matching marketplace offers.
            var searchPayload = new
            {
                verified = new { eq = true },
                rentable = new { eq = true },
                num_gpus = new { gte = Math.Max(1, request.GpuCount) },
                gpu_ram = request.MinVramGb.HasValue ? new { gte = request.MinVramGb.Value * 1024 } : null,
                dph_total = maxPrice.HasValue ? new { lte = maxPrice.Value } : null,
                order = new[] { new[] { "dph_total", "asc" } },
                limit = 10
            };

            using var searchReq = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/bundles/")
            {
                Content = new StringContent(JsonSerializer.Serialize(searchPayload), Encoding.UTF8, "application/json")
            };
            searchReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vast.ApiKey.Trim());

            using var searchResp = await client.SendAsync(searchReq, timeoutCts.Token);
            var searchBody = await searchResp.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!searchResp.IsSuccessStatusCode)
            {
                return RunPodComputeProvider.MapHttpFailure(searchResp.StatusCode, searchBody, "Vast.ai");
            }

            long? selectedOfferId = SelectOfferId(searchBody, request.GpuType);
            if (!selectedOfferId.HasValue)
            {
                return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                    ErrorCode: "PROVIDER_CAPACITY_EXHAUSTED",
                    SafeErrorMessage: "No matching Vast.ai GPU offers were found within the requested GPU, VRAM, and price constraints.");
            }

            // 2. Create instance from selected offer using the portable AutoMAUI inference image.
            var createPayload = new
            {
                image = request.DockerImage,
                disk = vast.DefaultDiskGb,
                env = containerEnv,
                label = $"automaui-{request.OperationId:N}"[..20]
            };

            using var createReq = new HttpRequestMessage(HttpMethod.Put, $"{baseUrl}/asks/{selectedOfferId.Value}/")
            {
                Content = new StringContent(JsonSerializer.Serialize(createPayload), Encoding.UTF8, "application/json")
            };
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vast.ApiKey.Trim());

            using var createResp = await client.SendAsync(createReq, timeoutCts.Token);
            var createBody = await createResp.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!createResp.IsSuccessStatusCode)
            {
                return RunPodComputeProvider.MapHttpFailure(createResp.StatusCode, createBody, "Vast.ai");
            }

            using var createDoc = JsonDocument.Parse(createBody);
            string? instanceId = createDoc.RootElement.TryGetProperty("new_contract", out var contractEl)
                ? contractEl.ToString()
                : null;

            if (string.IsNullOrWhiteSpace(instanceId))
            {
                return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                    ErrorCode: "PROVIDER_INVALID_RESPONSE",
                    SafeErrorMessage: "Vast.ai API did not return an instance contract identifier.");
            }

            return new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: ProvisioningLifecycleState.Starting,
                ProviderResourceId: instanceId,
                InferenceEndpoint: tunnelPublicEndpoint,
                TunnelEndpoint: tunnelPublicEndpoint);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_TIMEOUT",
                SafeErrorMessage: "Vast.ai provisioning request timed out.");
        }
    }

    /// <summary>
    /// Queries Vast.ai instance status and direct public IP/port mapping.
    /// </summary>
    public async Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        var vast = options.CurrentValue.VastAi;
        if (string.IsNullOrWhiteSpace(vast.ApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: "Vast.ai API key or instance ID is missing.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{vast.ApiBaseUrl.TrimEnd('/')}/instances/{Uri.EscapeDataString(operation.ProviderResourceId)}/");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vast.ApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: $"Vast.ai status query returned HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement.TryGetProperty("instances", out var instEl) && instEl.ValueKind == JsonValueKind.Object
            ? instEl
            : doc.RootElement;

        var actualStatus = root.TryGetProperty("actual_status", out var st) ? st.GetString() : null;
        var state = actualStatus?.ToLowerInvariant() switch
        {
            "running" => ProvisioningLifecycleState.Ready,
            "exited" or "destroyed" => ProvisioningLifecycleState.Terminated,
            _ => ProvisioningLifecycleState.Starting
        };

        var endpoint = operation.InferenceEndpoint;
        if (string.IsNullOrWhiteSpace(endpoint) &&
            operation.TunnelMode == TunnelMode.None &&
            root.TryGetProperty("public_ipaddr", out var ipEl) && ipEl.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(ipEl.GetString()))
        {
            endpoint = $"http://{ipEl.GetString()!.Trim()}:8080";
        }

        return new ComputeInstanceStatusResult(true, state, endpoint, operation.TunnelEndpoint,
            SafeDiagnosticMessage: $"Vast.ai instance '{operation.ProviderResourceId}' status: {actualStatus ?? "unknown"}.");
    }

    /// <summary>
    /// Refreshes Vast.ai instance endpoint metadata.
    /// </summary>
    public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        return GetStatusAsync(operation, cancellationToken);
    }

    /// <summary>
    /// Terminates a Vast.ai instance via <c>DELETE /instances/{id}/</c>.
    /// </summary>
    public async Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        var vast = options.CurrentValue.VastAi;
        if (string.IsNullOrWhiteSpace(vast.ApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return false;
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(HttpMethod.Delete, $"{vast.ApiBaseUrl.TrimEnd('/')}/instances/{Uri.EscapeDataString(operation.ProviderResourceId)}/");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vast.ApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
    }

    /// <summary>
    /// Selects the lowest-price matching offer ID from Vast.ai search JSON.
    /// </summary>
    private static long? SelectOfferId(string searchJson, string? preferredGpu)
    {
        using var doc = JsonDocument.Parse(searchJson);
        if (!doc.RootElement.TryGetProperty("offers", out var offers) || offers.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        long? firstFallback = null;
        foreach (var offer in offers.EnumerateArray())
        {
            if (!offer.TryGetProperty("id", out var idEl) || !idEl.TryGetInt64(out var id))
            {
                continue;
            }

            firstFallback ??= id;

            if (string.IsNullOrWhiteSpace(preferredGpu))
            {
                return id;
            }

            if (offer.TryGetProperty("gpu_name", out var gpuEl) &&
                gpuEl.ValueKind == JsonValueKind.String &&
                gpuEl.GetString()!.Contains(preferredGpu.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return id;
            }
        }

        return string.IsNullOrWhiteSpace(preferredGpu) ? firstFallback : null;
    }
}
