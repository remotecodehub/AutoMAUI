using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Provisioning;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// End-to-end HTTP integration tests for <see cref="ProvisionController"/> (<c>/api/v1/provision</c>),
/// multi-provider aggregate health checks (Healthy / Degraded / Unhealthy / NotConfigured),
/// duplicate-provisioning prevention, termination, secret redaction, and OpenAPI exposure.
/// </summary>
public sealed class ProvisionControllerHttpTests
{
    /// <summary>
    /// JSON serializer options matching server camelCase and string-enum conventions.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Exercises provisioning across multiple providers, duplicate prevention, multi-provider degraded health checks,
    /// Colab status endpoint, endpoint retrieval, termination, secret redaction, and OpenAPI docs.
    /// </summary>
    [Fact]
    public async Task ProvisionController_SupportsMultiProviderLifecycleHealthAndSecretRedaction()
    {
        var runPodProvider = new FakeComputeProvider(ComputeProviderKind.RunPod, "pod-rp-99", "https://rp-99.trycloudflare.com", isHealthy: true);
        var colabProvider = new FakeComputeProvider(ComputeProviderKind.GoogleColab, "automaui-inference", "https://colab-down.trycloudflare.com", isHealthy: false);
        var healthChecker = new FakeEndpointHealthChecker(op => op.Provider == ComputeProviderKind.RunPod);

        await using var factory = new ProvisionTestServerFactory([runPodProvider, colabProvider], healthChecker);
        using var client = factory.CreateClient();

        // 1. Before any provisioning -> health is NotConfigured.
        var initialHealth = await client.GetFromJsonAsync<AggregateInferenceHealthReport>("/api/v1/provision/health", JsonOptions);
        Assert.Equal(InferenceHealthAggregateStatus.NotConfigured, initialHealth!.AggregateStatus);

        // 2. Provision RunPod -> 201 Created and Ready.
        var rpResp = await client.PostAsJsonAsync("/api/v1/provision", new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.RunPod,
            GpuType = "RTX 4090",
            TunnelMode = TunnelMode.CloudflareQuickTunnel
        });
        Assert.Equal(HttpStatusCode.Created, rpResp.StatusCode);
        var rpInstance = await rpResp.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.Equal(ProvisioningLifecycleState.Ready, rpInstance!.State);

        // 3. Duplicate active provisioning rejected with 409 Conflict.
        var dupResp = await client.PostAsJsonAsync("/api/v1/provision", new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.RunPod,
            GpuType = "RTX 4090"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // 4. Provision Colab (unhealthy endpoint) -> succeeds provisioning, health marks Unhealthy without blocking RunPod.
        var colabResp = await client.PostAsJsonAsync("/api/v1/provision", new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.GoogleColab,
            GpuType = "T4"
        });
        Assert.Equal(HttpStatusCode.Created, colabResp.StatusCode);
        var colabInstance = await colabResp.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);

        // 5. Aggregate health across both active instances -> Degraded (1 healthy RunPod + 1 unhealthy Colab).
        var aggHealthResp = await client.GetAsync("/api/v1/provision/health");
        Assert.Equal(HttpStatusCode.OK, aggHealthResp.StatusCode);
        var aggHealthJson = await aggHealthResp.Content.ReadAsStringAsync();

        // Secret redaction check: none of the configured secrets appear anywhere in health JSON.
        Assert.DoesNotContain("SUPER_SECRET_HF_TOKEN", aggHealthJson, StringComparison.Ordinal);
        Assert.DoesNotContain("SUPER_SECRET_RUNPOD_KEY", aggHealthJson, StringComparison.Ordinal);
        Assert.DoesNotContain("SUPER_SECRET_INFERENCE_KEY", aggHealthJson, StringComparison.Ordinal);

        var aggHealth = JsonSerializer.Deserialize<AggregateInferenceHealthReport>(aggHealthJson, JsonOptions)!;
        Assert.Equal(InferenceHealthAggregateStatus.Degraded, aggHealth.AggregateStatus);
        Assert.Equal(1, aggHealth.HealthyCount);
        Assert.Equal(2, aggHealth.TotalCheckedCount);

        // 6. Latest cached health report endpoint returns 200 OK.
        var latestHealth = await client.GetFromJsonAsync<AggregateInferenceHealthReport>("/api/v1/provision/health/latest", JsonOptions);
        Assert.Equal(InferenceHealthAggregateStatus.Degraded, latestHealth!.AggregateStatus);

        // 7. Current ready endpoint returns RunPod's ready endpoint.
        var currentEndpoint = await client.GetFromJsonAsync<CurrentInferenceEndpointResponse>("/api/v1/provision/endpoint", JsonOptions);
        Assert.Equal(rpInstance.Id, currentEndpoint!.InstanceId);
        Assert.Equal("https://rp-99.trycloudflare.com", currentEndpoint.InferenceEndpoint);

        // 8. Colab status endpoint succeeds for Colab and returns 400 for non-Colab.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/provision/instances/{colabInstance!.Id}/colab")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/provision/instances/{rpInstance.Id}/colab")).StatusCode);

        // 9. Explicit termination transitions to Terminated; second termination returns 409 Conflict.
        var termResp = await client.PostAsync($"/api/v1/provision/instances/{rpInstance.Id}/terminate", null);
        Assert.Equal(HttpStatusCode.OK, termResp.StatusCode);
        var terminated = await termResp.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.Equal(ProvisioningLifecycleState.Terminated, terminated!.State);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/provision/instances/{rpInstance.Id}/terminate", null)).StatusCode);
    }

    /// <summary>
    /// Verifies OpenAPI documents all <c>/api/v1/provision</c> endpoints in Development mode.
    /// </summary>
    [Fact]
    public async Task OpenApiDocument_DocumentsProvisionEndpoints()
    {
        await using var factory = new TestServerFactory(environmentName: "Development");
        using var client = factory.CreateClient();

        var resp = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/v1/provision", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/instances", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/instances/active", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/instances/{instanceId}", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/instances/{instanceId}/colab", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/endpoint", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/health", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/health/latest", out _));
        Assert.True(paths.TryGetProperty("/api/v1/provision/instances/{instanceId}/terminate", out _));
    }

    /// <summary>
    /// Deterministic fake <see cref="IComputeProvider"/> for HTTP integration tests.
    /// </summary>
    private sealed class FakeComputeProvider(
        ComputeProviderKind kind,
        string resourceId,
        string endpoint,
        bool isHealthy) : IComputeProvider
    {
        public ComputeProviderKind ProviderKind => kind;

        public Task<ComputeProvisionResult> ProvisionAsync(ComputeProvisionRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: isHealthy ? ProvisioningLifecycleState.Ready : ProvisioningLifecycleState.Unhealthy,
                ProviderResourceId: resourceId,
                InferenceEndpoint: endpoint,
                TunnelEndpoint: endpoint,
                NotebookExecutionStatus: kind == ComputeProviderKind.GoogleColab ? "Completed" : null));
        }

        public Task<ComputeInstanceStatusResult> GetStatusAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ComputeInstanceStatusResult(
                isHealthy,
                isHealthy ? ProvisioningLifecycleState.Ready : ProvisioningLifecycleState.Unhealthy,
                endpoint,
                endpoint,
                kind == ComputeProviderKind.GoogleColab ? (isHealthy ? "Connected" : "Disconnected") : null,
                "Fake status"));
        }

        public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default)
            => GetStatusAsync(operation, cancellationToken);

        public Task<bool> TerminateAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    /// <summary>
    /// Deterministic fake <see cref="IInferenceEndpointHealthChecker"/> for HTTP integration tests.
    /// </summary>
    private sealed class FakeEndpointHealthChecker(Func<ProvisioningOperation, bool> isHealthy) : IInferenceEndpointHealthChecker
    {
        public Task<InferenceInstanceHealthReport> CheckInstanceAsync(
            ProvisioningOperation operation,
            string? notebookStatusOverride = null,
            CancellationToken cancellationToken = default)
        {
            var healthy = isHealthy(operation);
            return Task.FromResult(new InferenceInstanceHealthReport(
                operation.Id,
                operation.Provider,
                operation.ProviderResourceId,
                operation.RequestedGpuType,
                operation.ModelRepoId,
                operation.ModelFilename,
                notebookStatusOverride ?? operation.NotebookExecutionStatus,
                ModelAvailable: healthy,
                RuntimeStatus: healthy ? "Ready" : "Unhealthy",
                EndpointAvailable: healthy,
                TunnelStatus: healthy ? "Connected" : "Unavailable",
                AuthenticationStatus: healthy ? "Valid" : "NotChecked",
                ModelsEndpointSucceeded: healthy,
                IdentifiedModelId: healthy ? operation.ModelFilename : null,
                SmokeTestSucceeded: healthy,
                LatencyMilliseconds: healthy ? 42.5 : null,
                LastSuccessfulCheckAtUtc: healthy ? DateTimeOffset.UtcNow : null,
                LastFailureDetails: healthy ? null : "Simulated provider outage.",
                OperationalState: healthy ? ProvisioningLifecycleState.Ready : ProvisioningLifecycleState.Unhealthy));
        }
    }

    /// <summary>
    /// Test host factory configuring isolated SQLite, fake providers, fake health checker, and dummy secrets for redaction tests.
    /// </summary>
    private sealed class ProvisionTestServerFactory(
        IReadOnlyList<IComputeProvider> providers,
        IInferenceEndpointHealthChecker healthChecker) : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(), $"automaui-provision-test-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["HF_TOKEN"] = "SUPER_SECRET_HF_TOKEN",
                    ["RUNPOD_API_KEY"] = "SUPER_SECRET_RUNPOD_KEY",
                    ["AUTOMAI_INFERENCE_API_KEY"] = "SUPER_SECRET_INFERENCE_KEY"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IComputeProvider>();
                foreach (var p in providers)
                {
                    services.AddSingleton(p);
                }

                services.RemoveAll<IInferenceEndpointHealthChecker>();
                services.AddSingleton(healthChecker);
                TestServerFactory.AddTestRootAuthAndFakeEmail(services);
            });
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            SqliteConnection.ClearAllPools();
            foreach (var path in new[] { _databasePath, $"{_databasePath}-wal", $"{_databasePath}-shm" })
            {
                if (File.Exists(path))
                {
                    try { File.Delete(path); } catch (IOException) { }
                }
            }
        }
    }
}
