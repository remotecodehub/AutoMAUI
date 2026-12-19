using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Provisioning;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies the narrowly scoped Stage 09.01 follow-up endpoints supporting Client Stage 04:
/// <c>POST /api/inference/chat</c> and opt-in authenticated <c>/api/v1/provision/admin/config</c>.
/// </summary>
public sealed class InferenceChatAndAdminConfigTests
{
    /// <summary>Verifies <c>POST /api/inference/chat</c> rejects empty prompts with HTTP 400.</summary>
    [Fact]
    public async Task InferenceChat_EmptyPrompt_ReturnsBadRequest()
    {
        await using var factory = new TestServerFactory("Development");
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/inference/chat", new InferenceChatRequest { Prompt = "   " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Verifies <c>POST /api/inference/chat</c> returns a valid assistant reply through <see cref="IInferenceProvider"/>.</summary>
    [Fact]
    public async Task InferenceChat_WithFakeProvider_ReturnsReplyAndLatency()
    {
        await using var baseFactory = new TestServerFactory("Development");
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IInferenceProvider>();
                var fake = new FakeInferenceProvider
                {
                    ProviderName = "FakeChat",
                    GenerationHandler = (_, _) => Task.FromResult(
                        StructuredGenerationResult.Success("""{"reply":"Operational chat OK."}""", "qwen2.5-test"))
                };
                fake.SetState(InferenceProviderState.Ready, "Ready");
                services.AddSingleton<IInferenceProvider>(fake);
            });
        });

        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/inference/chat", new InferenceChatRequest { Prompt = "Ping" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Operational chat OK.", doc.RootElement.GetProperty("reply").GetString());
        Assert.Equal("qwen2.5-test", doc.RootElement.GetProperty("modelId").GetString());
    }

    /// <summary>Verifies <c>/api/v1/provision/admin/config</c> fails closed (HTTP 403) by default when disabled.</summary>
    [Fact]
    public async Task AdminConfig_DisabledByDefault_FailsClosedWithForbidden()
    {
        await using var factory = new TestServerFactory("Development");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/provision/admin/config");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// Verifies <c>/api/v1/provision/admin/config</c> requires a valid admin key and never leaks secret values in responses.
    /// </summary>
    [Fact]
    public async Task AdminConfig_WhenOptedIn_RequiresAdminKeyAndReturnsOnlySecretFreeMetadata()
    {
        const string adminKey = "test-bootstrap-admin-key-98765";
        const string secretRunPodKey = "rp_live_super_secret_value_12345";

        var overrides = new Dictionary<string, string?>
        {
            ["Provisioning:AdminConfiguration:Enabled"] = "true",
            ["Provisioning:AdminConfiguration:BootstrapAdminKey"] = adminKey,
            ["Provisioning:AdminConfiguration:AllowHttpInDevelopment"] = "true"
        };

        await using var factory = new TestServerFactory("Development", overrides);
        using var client = factory.CreateClient();

        // Wrong key -> 401
        using var badReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/provision/admin/config");
        badReq.Headers.Add("X-AutoMAUI-Admin-Key", "wrong-key");
        using var badResp = await client.SendAsync(badReq);
        Assert.Equal(HttpStatusCode.Unauthorized, badResp.StatusCode);

        // Valid key -> PUT updates in-memory secret and returns only boolean metadata
        using var updateReq = new HttpRequestMessage(HttpMethod.Put, "/api/v1/provision/admin/config")
        {
            Content = JsonContent.Create(new UpdateAdminConfigurationRequest
            {
                RunPodApiKey = secretRunPodKey,
                DefaultDockerImage = "ghcr.io/remotecodehub/automaui-inference:v0.4.0"
            })
        };
        updateReq.Headers.Add("X-AutoMAUI-Admin-Key", adminKey);
        using var updateResp = await client.SendAsync(updateReq);

        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var rawBody = await updateResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(secretRunPodKey, rawBody);
        Assert.DoesNotContain(adminKey, rawBody);

        using var doc = JsonDocument.Parse(rawBody);
        Assert.True(doc.RootElement.GetProperty("runPodApiKeyConfigured").GetBoolean());
        Assert.Equal("ghcr.io/remotecodehub/automaui-inference:v0.4.0", doc.RootElement.GetProperty("defaultDockerImage").GetString());
    }
}
