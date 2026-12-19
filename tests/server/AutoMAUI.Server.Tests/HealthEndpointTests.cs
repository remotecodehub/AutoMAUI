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
}
