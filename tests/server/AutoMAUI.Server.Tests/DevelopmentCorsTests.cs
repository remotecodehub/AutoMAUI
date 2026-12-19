using System.Net;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies development-only CORS behavior for the standalone Blazor WebAssembly host.
/// </summary>
public sealed class DevelopmentCorsTests
{
    /// <summary>
    /// The expected standalone Blazor WebAssembly development origin.
    /// </summary>
    private const string WasmDevelopmentOrigin = "http://localhost:5280";

    /// <summary>
    /// Verifies that in Development, health endpoints emit the exact allowed origin without wildcards or credentials.
    /// </summary>
    /// <param name="path">The health endpoint path to probe.</param>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task DevelopmentEnvironment_HealthEndpoints_AllowWasmOriginWithoutWildcardOrCredentials(string path)
    {
        await using var factory = new TestServerFactory(environmentName: "Development");
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Origin", WasmDevelopmentOrigin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins));
        Assert.Equal([WasmDevelopmentOrigin], allowedOrigins.ToArray());
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    /// <summary>
    /// Verifies that in Development, CORS preflight requests for API endpoints succeed for the WASM dev origin.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DevelopmentEnvironment_PreflightRequest_AllowsWasmOriginAndApiHeaders()
    {
        await using var factory = new TestServerFactory(environmentName: "Development");
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/workflows");
        request.Headers.Add("Origin", WasmDevelopmentOrigin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowedOrigins));
        Assert.Equal([WasmDevelopmentOrigin], allowedOrigins.ToArray());
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    /// <summary>
    /// Verifies that untrusted origins are not granted CORS headers even in Development.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task DevelopmentEnvironment_UntrustedOrigin_IsNotAllowed()
    {
        await using var factory = new TestServerFactory(environmentName: "Development");
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", "https://untrusted.example");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    /// <summary>
    /// Verifies that the development CORS policy is not active in Production.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task ProductionEnvironment_DoesNotApplyDevelopmentCorsPolicy()
    {
        await using var factory = new TestServerFactory(environmentName: "Production");
        using var client = factory.CreateClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", WasmDevelopmentOrigin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
