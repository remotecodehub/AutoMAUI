using System.Net;
using System.Text.Json;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies Scalar REST API documentation and OpenAPI endpoint exposure rules across
/// Development, Production, explicit <c>AUTOMAI_SCALAR_ENABLED</c> overrides, and invalid configuration values.
/// </summary>
public sealed class ScalarEndpointTests
{
    /// <summary>
    /// Ensures Development enables Scalar at <c>/scalar</c> and OpenAPI at <c>/openapi/v1.json</c> by default.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task DevelopmentDefault_ExposesScalarAndOpenApiEndpoints()
    {
        await using var factory = new TestServerFactory("Development");
        using var client = factory.CreateClient();

        using var scalarResponse = await client.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.OK, scalarResponse.StatusCode);

        using var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);

        using var doc = JsonDocument.Parse(await openApiResponse.Content.ReadAsStringAsync());
        var paths = doc.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/models/status", out _));
    }

    /// <summary>
    /// Ensures Production disables Scalar and interactive OpenAPI endpoints by default.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task ProductionDefault_DoesNotExposeScalarOrOpenApiEndpoints()
    {
        await using var factory = new TestServerFactory("Production");
        using var client = factory.CreateClient();

        using var scalarResponse = await client.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.NotFound, scalarResponse.StatusCode);

        using var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.NotFound, openApiResponse.StatusCode);
    }

    /// <summary>
    /// Ensures Production exposes Scalar and OpenAPI when <c>AUTOMAI_SCALAR_ENABLED=true</c> is explicitly set.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task Production_WithExplicitScalarEnabledTrue_ExposesScalarAndOpenApi()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["AUTOMAI_SCALAR_ENABLED"] = "true",
            ["Provisioning:HuggingFaceToken"] = "hf_must_not_leak",
            ["Provisioning:RunPod:ApiKey"] = "rp_must_not_leak"
        };

        await using var factory = new TestServerFactory("Production", overrides);
        using var client = factory.CreateClient();

        using var scalarResponse = await client.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.OK, scalarResponse.StatusCode);

        using var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);

        var openApiBody = await openApiResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hf_must_not_leak", openApiBody, StringComparison.Ordinal);
        Assert.DoesNotContain("rp_must_not_leak", openApiBody, StringComparison.Ordinal);
    }

    /// <summary>
    /// Ensures Development disables Scalar and OpenAPI when <c>AUTOMAI_SCALAR_ENABLED=false</c> is explicitly set.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task Development_WithExplicitScalarEnabledFalse_DisablesScalarAndOpenApi()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["AUTOMAI_SCALAR_ENABLED"] = "false"
        };

        await using var factory = new TestServerFactory("Development", overrides);
        using var client = factory.CreateClient();

        using var scalarResponse = await client.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.NotFound, scalarResponse.StatusCode);

        using var openApiResponse = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.NotFound, openApiResponse.StatusCode);
    }

    /// <summary>
    /// Ensures non-boolean values for <c>AUTOMAI_SCALAR_ENABLED</c> fail fast with a clear configuration error.
    /// </summary>
    [Fact]
    public void InvalidScalarEnabledValue_ThrowsClearInvalidOperationException()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["AUTOMAI_SCALAR_ENABLED"] = "not-a-boolean"
        };

        using var factory = new TestServerFactory("Production", overrides);
        var ex = Assert.Throws<InvalidOperationException>(() => _ = factory.CreateClient());
        Assert.Contains("AUTOMAI_SCALAR_ENABLED", ex.Message, StringComparison.Ordinal);
    }
}
