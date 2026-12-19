using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies server startup, liveness, and readiness health endpoints.
/// </summary>
public sealed class HealthEndpointTests
{
    /// <summary>
    /// Ensures the liveness endpoint responds with HTTP 200 and structured JSON.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task LivenessEndpoint_ReturnsHealthyJsonResponse()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal("AutoMAUI.Server", root.GetProperty("service").GetString());
        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("self").GetProperty("status").GetString());
        Assert.False(root.GetProperty("checks").TryGetProperty("readiness", out _));
    }

    /// <summary>
    /// Ensures the readiness endpoint responds with HTTP 200 and includes the readiness check.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ReadinessEndpoint_ReturnsHealthyJsonResponse()
    {
        await using var factory = new TestServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal("Healthy", root.GetProperty("status").GetString());
        Assert.Equal("Healthy", root.GetProperty("checks").GetProperty("readiness").GetProperty("status").GetString());
        Assert.False(root.GetProperty("checks").TryGetProperty("self", out _));
    }

    /// <summary>
    /// Ensures server configuration overrides are applied to the host and health responses.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ServerStartup_AppliesConfigurationOverridesToHostAndHealthResponses()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["Server:ServiceName"] = "AutoMAUI.Server.Test",
            ["Server:ShutdownTimeoutSeconds"] = "12"
        };

        await using var factory = new TestServerFactory("Production", overrides);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("AutoMAUI.Server.Test", document.RootElement.GetProperty("service").GetString());

        var hostOptions = factory.Services.GetRequiredService<IOptions<HostOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(12), hostOptions.ShutdownTimeout);
    }

    /// <summary>
    /// Ensures the readiness endpoint exposes individually identifiable granular checks
    /// for host readiness, server configuration, inference provider, and model availability.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ReadinessEndpoint_ReportsGranularIdentifiableChecksAndDistinguishesStates()
    {
        var tempModelsDir = Path.Combine(Path.GetTempPath(), $"automaui-health-models-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempModelsDir);
        try
        {
            var overrides = new Dictionary<string, string?>
            {
                ["ModelStorage:ModelsDirectory"] = tempModelsDir,
                ["ModelStorage:RepositoryId"] = "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
                ["ModelStorage:Filename"] = "qwen2.5-1.5b-instruct-q4_k_m.gguf",
                ["ModelStorage:MinimumValidFileSizeBytes"] = "64"
            };

            await using var factory = new TestServerFactory("Production", overrides);
            using var client = factory.CreateClient();

            // Initially model is configured but not yet downloaded locally -> state "configured", overall Degraded (HTTP 200).
            using var configuredResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, configuredResp.StatusCode);

            using var configuredDoc = JsonDocument.Parse(await configuredResp.Content.ReadAsStringAsync());
            var checks = configuredDoc.RootElement.GetProperty("checks");

            Assert.Equal("ready", checks.GetProperty("readiness").GetProperty("state").GetString());
            Assert.Equal("ready", checks.GetProperty("server_configuration").GetProperty("state").GetString());
            Assert.Equal("unconfigured", checks.GetProperty("inference_provider").GetProperty("state").GetString());
            Assert.Equal("configured", checks.GetProperty("model_availability").GetProperty("state").GetString());

            // Once a valid model file exists in ModelsDirectory, model_availability transitions to "ready" and overall Healthy.
            var modelFile = Path.Combine(tempModelsDir, "qwen2.5-1.5b-instruct-q4_k_m.gguf");
            await File.WriteAllBytesAsync(modelFile, new byte[128]);

            using var readyResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

            using var readyDoc = JsonDocument.Parse(await readyResp.Content.ReadAsStringAsync());
            Assert.Equal("Healthy", readyDoc.RootElement.GetProperty("status").GetString());
            Assert.Equal("ready", readyDoc.RootElement.GetProperty("checks").GetProperty("model_availability").GetProperty("state").GetString());
        }
        finally
        {
            if (Directory.Exists(tempModelsDir))
            {
                Directory.Delete(tempModelsDir, recursive: true);
            }
        }
    }
}
