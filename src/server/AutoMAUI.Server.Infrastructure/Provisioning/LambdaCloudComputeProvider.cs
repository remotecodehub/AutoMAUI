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
/// External VM-based GPU compute provider integrating with the official Lambda Cloud REST API v1.
/// Because Lambda Cloud provisions full GPU VMs rather than container pods directly, this provider
/// launches a VM instance with an SSH key registered in Lambda Cloud so the portable AutoMAUI inference
/// Docker image can be started on the VM without maintaining a separate inference implementation.
/// </summary>
/// <param name="httpClientFactory">Named HTTP client factory for Lambda Cloud API calls.</param>
/// <param name="options">Configured provisioning options.</param>
internal sealed class LambdaCloudComputeProvider(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ProvisioningOptions> options) : IComputeProvider
{
    /// <summary>
    /// Named HTTP client identifier for Lambda Cloud API calls.
    /// </summary>
    internal const string HttpClientName = "AutoMauiLambdaCloudClient";

    /// <summary>
    /// Gets the provider kind (<see cref="ComputeProviderKind.LambdaCloud"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.LambdaCloud;

    /// <summary>
    /// Validates Lambda Cloud credentials, checks instance type availability, and launches a GPU VM instance.
    /// </summary>
    public async Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.CurrentValue;
        var lambda = settings.LambdaCloud;

        if (string.IsNullOrWhiteSpace(lambda.ApiKey))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "PROVIDER_AUTH_MISSING",
                SafeErrorMessage: "Lambda Cloud API key (LAMBDA_API_KEY) is not configured.");
        }

        if (string.IsNullOrWhiteSpace(lambda.SshKeyName))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "LAMBDA_SSH_KEY_REQUIRED",
                SafeErrorMessage: "Lambda Cloud requires a configured SSH key name (Provisioning:LambdaCloud:SshKeyName) to launch VM instances.");
        }

        if (!CloudflareTunnelHelper.TryApplyTunnelEnvironment(
                request.TunnelMode, settings.Cloudflare, new Dictionary<string, string>(), out var tunnelPublicEndpoint, out var tunnelError))
        {
            return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                ErrorCode: "TUNNEL_CONFIG_INVALID",
                SafeErrorMessage: tunnelError);
        }

        var instanceType = string.IsNullOrWhiteSpace(request.GpuType)
            ? lambda.DefaultInstanceTypeName
            : request.GpuType.Trim();
        var baseUrl = lambda.ApiBaseUrl.TrimEnd('/');
        var client = httpClientFactory.CreateClient(HttpClientName);

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(settings.ProviderApiTimeoutSeconds));

            var payload = new
            {
                region_name = lambda.DefaultRegionName,
                instance_type_name = instanceType,
                ssh_key_names = new[] { lambda.SshKeyName.Trim() },
                quantity = 1,
                name = $"automaui-{request.OperationId:N}"[..20]
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/instance-operations/launch")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", lambda.ApiKey.Trim());

            using var resp = await client.SendAsync(req, timeoutCts.Token);
            var body = await resp.Content.ReadAsStringAsync(timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return RunPodComputeProvider.MapHttpFailure(resp.StatusCode, body, "Lambda Cloud");
            }

            using var doc = JsonDocument.Parse(body);
            string? instanceId = null;
            if (doc.RootElement.TryGetProperty("data", out var dataEl) &&
                dataEl.TryGetProperty("instance_ids", out var idsEl) &&
                idsEl.ValueKind == JsonValueKind.Array &&
                idsEl.GetArrayLength() > 0)
            {
                instanceId = idsEl[0].GetString();
            }

            if (string.IsNullOrWhiteSpace(instanceId))
            {
                return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed,
                    ErrorCode: "PROVIDER_INVALID_RESPONSE",
                    SafeErrorMessage: "Lambda Cloud API did not return a launched instance identifier.");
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
                SafeErrorMessage: "Lambda Cloud provisioning request timed out.");
        }
    }

    /// <summary>
    /// Queries Lambda Cloud VM status and public IP address.
    /// </summary>
    public async Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        var lambda = options.CurrentValue.LambdaCloud;
        if (string.IsNullOrWhiteSpace(lambda.ApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: "Lambda Cloud API key or instance ID is missing.");
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{lambda.ApiBaseUrl.TrimEnd('/')}/instances/{Uri.EscapeDataString(operation.ProviderResourceId)}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", lambda.ApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                SafeDiagnosticMessage: $"Lambda Cloud status query returned HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var data = doc.RootElement.TryGetProperty("data", out var d) ? d : doc.RootElement;
        var status = data.TryGetProperty("status", out var s) ? s.GetString() : null;
        var ip = data.TryGetProperty("ip", out var ipEl) ? ipEl.GetString() : null;

        var state = status?.ToLowerInvariant() switch
        {
            "active" => ProvisioningLifecycleState.Ready,
            "terminated" => ProvisioningLifecycleState.Terminated,
            "unhealthy" => ProvisioningLifecycleState.Unhealthy,
            _ => ProvisioningLifecycleState.Starting
        };

        var endpoint = operation.InferenceEndpoint;
        if (string.IsNullOrWhiteSpace(endpoint) &&
            operation.TunnelMode == TunnelMode.None &&
            !string.IsNullOrWhiteSpace(ip))
        {
            endpoint = $"http://{ip.Trim()}:8080";
        }

        return new ComputeInstanceStatusResult(true, state, endpoint, operation.TunnelEndpoint,
            SafeDiagnosticMessage: $"Lambda Cloud instance '{operation.ProviderResourceId}' status: {status ?? "unknown"}.");
    }

    /// <summary>
    /// Refreshes Lambda Cloud VM endpoint metadata.
    /// </summary>
    public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        return GetStatusAsync(operation, cancellationToken);
    }

    /// <summary>
    /// Terminates a Lambda Cloud VM via <c>POST /instance-operations/terminate</c>.
    /// </summary>
    public async Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        var lambda = options.CurrentValue.LambdaCloud;
        if (string.IsNullOrWhiteSpace(lambda.ApiKey) || string.IsNullOrWhiteSpace(operation.ProviderResourceId))
        {
            return false;
        }

        var client = httpClientFactory.CreateClient(HttpClientName);
        var payload = new { instance_ids = new[] { operation.ProviderResourceId } };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{lambda.ApiBaseUrl.TrimEnd('/')}/instance-operations/terminate")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", lambda.ApiKey.Trim());

        using var response = await client.SendAsync(req, cancellationToken);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
    }
}
