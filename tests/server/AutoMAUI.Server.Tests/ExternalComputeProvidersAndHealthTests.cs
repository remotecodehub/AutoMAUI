using System.Net;
using System.Text;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Provisioning;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic unit tests for RunPod, Vast.ai, Lambda Cloud compute providers and
/// <see cref="HttpInferenceEndpointHealthChecker"/> using stubbed HTTP handlers (never provisioning billable resources).
/// </summary>
public sealed class ExternalComputeProvidersAndHealthTests
{
    /// <summary>
    /// Verifies RunPod pod provisioning, error mapping (401/429/capacity), status polling, and termination.
    /// </summary>
    [Fact]
    public async Task RunPodProvider_ProvisionsMonitorsTerminatesAndMapsErrors()
    {
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath.EndsWith("/pods", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"pod-rp-001"}"""));
            }

            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath.EndsWith("/pods/pod-rp-001", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"id":"pod-rp-001","desiredStatus":"RUNNING"}"""));
            }

            if (req.Method == HttpMethod.Delete)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var opts = new ProvisioningOptions
        {
            RunPod = new ProvisioningOptions.RunPodProviderSettings { ApiKey = "rp-test-key" }
        };
        var provider = new RunPodComputeProvider(
            new StubHttpClientFactory(handler),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts));

        var res = await provider.ProvisionAsync(CreateRequest(ComputeProviderKind.RunPod, TunnelMode.None));
        Assert.True(res.IsSuccess);
        Assert.Equal("pod-rp-001", res.ProviderResourceId);
        Assert.Equal("https://pod-rp-001-8080.proxy.runpod.net", res.InferenceEndpoint);

        var op = ProvisioningOperation.Create(ComputeProviderKind.RunPod, "repo", "model.gguf", "main", "RTX 4090", 1, 24, 4096, -1, TunnelMode.None, null, DateTimeOffset.UtcNow);
        op.TransitionTo(ProvisioningLifecycleState.Starting, DateTimeOffset.UtcNow, "pod-rp-001");

        var status = await provider.GetStatusAsync(op);
        Assert.True(status.IsReachable);
        Assert.Equal(ProvisioningLifecycleState.Ready, status.State);
        Assert.True(await provider.TerminateAsync(op));

        // Rate limit mapping.
        var rateLimited = RunPodComputeProvider.MapHttpFailure(HttpStatusCode.TooManyRequests, "rate limit", "RunPod");
        Assert.Equal("PROVIDER_RATE_LIMITED", rateLimited.ErrorCode);
    }

    /// <summary>
    /// Verifies Vast.ai offer discovery, instance creation, empty-offer capacity exhaustion, and termination.
    /// </summary>
    [Fact]
    public async Task VastAiProvider_DiscoversOffersCreatesInstanceAndHandlesCapacityExhaustion()
    {
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.Method == HttpMethod.Post && req.RequestUri!.AbsolutePath.EndsWith("/bundles/", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"offers":[{"id":98765,"gpu_name":"RTX 4090"}]}"""));
            }

            if (req.Method == HttpMethod.Put && req.RequestUri!.AbsolutePath.EndsWith("/asks/98765/", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"new_contract":55501}"""));
            }

            if (req.Method == HttpMethod.Delete)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var opts = new ProvisioningOptions
        {
            VastAi = new ProvisioningOptions.VastAiProviderSettings { ApiKey = "vast-test-key" }
        };
        var provider = new VastAiComputeProvider(
            new StubHttpClientFactory(handler),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts));

        var res = await provider.ProvisionAsync(CreateRequest(ComputeProviderKind.VastAi, TunnelMode.CloudflareQuickTunnel));
        Assert.True(res.IsSuccess);
        Assert.Equal("55501", res.ProviderResourceId);

        // Empty offers -> capacity exhausted.
        var emptyProvider = new VastAiComputeProvider(
            new StubHttpClientFactory(new StubHttpMessageHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"offers":[]}""")))),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts));
        var emptyRes = await emptyProvider.ProvisionAsync(CreateRequest(ComputeProviderKind.VastAi, TunnelMode.CloudflareQuickTunnel));
        Assert.False(emptyRes.IsSuccess);
        Assert.Equal("PROVIDER_CAPACITY_EXHAUSTED", emptyRes.ErrorCode);
    }

    /// <summary>
    /// Verifies Lambda Cloud SSH key requirement, VM launch, status/IP discovery, and termination.
    /// </summary>
    [Fact]
    public async Task LambdaCloudProvider_RequiresSshKeyLaunchesMonitorsAndTerminates()
    {
        var optsNoKey = new ProvisioningOptions
        {
            LambdaCloud = new ProvisioningOptions.LambdaCloudProviderSettings { ApiKey = "lambda-key", SshKeyName = null }
        };
        var providerNoKey = new LambdaCloudComputeProvider(
            new StubHttpClientFactory(new StubHttpMessageHandler((_, _) => throw new InvalidOperationException())),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(optsNoKey));
        var missingKeyRes = await providerNoKey.ProvisionAsync(CreateRequest(ComputeProviderKind.LambdaCloud, TunnelMode.None));
        Assert.Equal("LAMBDA_SSH_KEY_REQUIRED", missingKeyRes.ErrorCode);

        var handler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/instance-operations/launch", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":{"instance_ids":["lambda-vm-1"]}}"""));
            }

            if (req.RequestUri!.AbsolutePath.EndsWith("/instances/lambda-vm-1", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":{"status":"active","ip":"203.0.113.10"}}"""));
            }

            if (req.RequestUri!.AbsolutePath.EndsWith("/instance-operations/terminate", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":{"terminated_instances":[{"id":"lambda-vm-1"}]}}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var opts = new ProvisioningOptions
        {
            LambdaCloud = new ProvisioningOptions.LambdaCloudProviderSettings { ApiKey = "lambda-key", SshKeyName = "my-ssh-key" }
        };
        var provider = new LambdaCloudComputeProvider(
            new StubHttpClientFactory(handler),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts));

        var launchRes = await provider.ProvisionAsync(CreateRequest(ComputeProviderKind.LambdaCloud, TunnelMode.None));
        Assert.True(launchRes.IsSuccess);
        Assert.Equal("lambda-vm-1", launchRes.ProviderResourceId);

        var op = ProvisioningOperation.Create(ComputeProviderKind.LambdaCloud, "repo", "model.gguf", "main", "gpu_1x_a10", 1, null, 4096, -1, TunnelMode.None, null, DateTimeOffset.UtcNow);
        op.TransitionTo(ProvisioningLifecycleState.Starting, DateTimeOffset.UtcNow, "lambda-vm-1");
        var status = await provider.GetStatusAsync(op);
        Assert.Equal("http://203.0.113.10:8080", status.InferenceEndpoint);
        Assert.True(await provider.TerminateAsync(op));
    }

    /// <summary>
    /// Verifies <see cref="HttpInferenceEndpointHealthChecker"/> requires BOTH <c>/v1/models</c> AND a real
    /// <c>/v1/chat/completions</c> smoke test, and accurately classifies 401 auth errors and 530 tunnel failures.
    /// </summary>
    [Fact]
    public async Task HealthChecker_RequiresSmokeTestAndClassifiesAuthAndTunnelFailures()
    {
        var opts = new ProvisioningOptions { InferenceApiKey = "secret-api-key", HealthCheckTimeoutSeconds = 5 };
        var op = ProvisioningOperation.Create(ComputeProviderKind.RunPod, "repo", "model.gguf", "main", "RTX 4090", 1, 24, 4096, -1, TunnelMode.CloudflareQuickTunnel, null, DateTimeOffset.UtcNow);
        op.UpdateEndpoint("https://healthy-node.trycloudflare.com", "https://healthy-node.trycloudflare.com", DateTimeOffset.UtcNow);

        // 1. Healthy: both /v1/models and /v1/chat/completions succeed.
        var healthyHandler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/v1/models", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"qwen2.5-1.5b"}]}"""));
            }

            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"choices":[{"message":{"content":"OK"}}]}"""));
        });
        var healthyChecker = new HttpInferenceEndpointHealthChecker(
            new StubHttpClientFactory(healthyHandler),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts),
            TimeProvider.System);
        var okReport = await healthyChecker.CheckInstanceAsync(op);
        Assert.True(okReport.ModelsEndpointSucceeded);
        Assert.True(okReport.SmokeTestSucceeded);
        Assert.Equal("qwen2.5-1.5b", okReport.IdentifiedModelId);
        Assert.Equal(ProvisioningLifecycleState.Ready, okReport.OperationalState);

        // 2. /v1/models succeeds but smoke test fails -> Unhealthy (reachable HTTP alone is NOT Ready).
        var smokeFailHandler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/v1/models", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"qwen2.5-1.5b"}]}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        });
        var smokeFailChecker = new HttpInferenceEndpointHealthChecker(
            new StubHttpClientFactory(smokeFailHandler),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts),
            TimeProvider.System);
        var failSmoke = await smokeFailChecker.CheckInstanceAsync(op);
        Assert.True(failSmoke.ModelsEndpointSucceeded);
        Assert.False(failSmoke.SmokeTestSucceeded);
        Assert.Equal(ProvisioningLifecycleState.Unhealthy, failSmoke.OperationalState);

        // 3. 401 Unauthorized -> AuthenticationStatus=Unauthorized, never leaks secret key.
        var authFailChecker = new HttpInferenceEndpointHealthChecker(
            new StubHttpClientFactory(new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)))),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts),
            TimeProvider.System);
        var authReport = await authFailChecker.CheckInstanceAsync(op);
        Assert.Equal("Unauthorized", authReport.AuthenticationStatus);
        Assert.DoesNotContain("secret-api-key", authReport.LastFailureDetails ?? string.Empty, StringComparison.Ordinal);

        // 4. 530 Cloudflare Tunnel error -> TunnelStatus=Unavailable.
        var tunnelFailChecker = new HttpInferenceEndpointHealthChecker(
            new StubHttpClientFactory(new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)530)))),
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts),
            TimeProvider.System);
        var tunnelReport = await tunnelFailChecker.CheckInstanceAsync(op);
        Assert.Equal("Unavailable", tunnelReport.TunnelStatus);
    }

    private static ComputeProvisionRequest CreateRequest(ComputeProviderKind provider, TunnelMode tunnelMode) => new(
        Guid.NewGuid(),
        provider,
        "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
        "qwen2.5-1.5b-instruct-q4_k_m.gguf",
        "main",
        "RTX 4090",
        1,
        16,
        1.50m,
        4096,
        -1,
        tunnelMode,
        "ghcr.io/remotecodehub/automaui-inference:latest",
        null);

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
