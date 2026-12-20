using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.SelfHosted;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using AutoMAUI.Server.Domain.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using AutoMAUI.Server.Infrastructure.Inference.SelfHosted;
using AutoMAUI.Server.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Comprehensive tests for the Self-Hosted OpenAI-compatible <see cref="Application.Inference.Ports.IInferenceProvider"/>:
/// CRUD, encrypted secret storage, credential isolation across profiles, automatic single-model discovery (0, 1, >1),
/// auth failure, SSRF/redirect/private-network protection, dynamic active provider switching without restart,
/// real structured inference through <see cref="IInferenceService"/>, and zero secret leakage.
/// </summary>
public sealed partial class SelfHostedInferenceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"Temporary Password:\s*(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex TempPasswordRegex();

    /// <summary>
    /// Verifies SSRF destination validation rules: blocks cloud metadata unconditionally, blocks private/loopback
    /// when opt-in is false, allows private/LAN when opt-in is true, and rejects embedded credentials and invalid schemes.
    /// </summary>
    [Fact]
    public async Task EndpointValidator_EnforcesSsrfMetadataAndPrivateNetworkPolicy()
    {
        var resolver = new StubHostAddressResolver(new Dictionary<string, IPAddress[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["lan-llm.local"] = [IPAddress.Parse("192.168.1.50")],
            ["public-llm.example"] = [IPAddress.Parse("93.184.216.34")],
            ["rebind-meta.example"] = [IPAddress.Parse("169.254.169.254")]
        });

        var validator = new SsrfSafeSelfHostedEndpointValidator(resolver);

        // Cloud metadata is ALWAYS blocked, even with allowPrivateNetwork=true.
        var metaIp = await validator.ValidateDestinationAsync("http://169.254.169.254/latest", allowPrivateNetwork: true);
        Assert.False(metaIp.IsAllowed);
        Assert.Equal("SELF_HOSTED_SSRF_ADDRESS_BLOCKED", metaIp.ErrorCode);

        var metaHost = await validator.ValidateDestinationAsync("http://metadata.google.internal", allowPrivateNetwork: true);
        Assert.False(metaHost.IsAllowed);
        Assert.Equal("SELF_HOSTED_SSRF_METADATA_BLOCKED", metaHost.ErrorCode);

        var rebindMeta = await validator.ValidateDestinationAsync("http://rebind-meta.example:8080", allowPrivateNetwork: true);
        Assert.False(rebindMeta.IsAllowed);
        Assert.Equal("SELF_HOSTED_SSRF_ADDRESS_BLOCKED", rebindMeta.ErrorCode);

        // Private LAN blocked by default, allowed when explicitly enabled.
        var lanDenied = await validator.ValidateDestinationAsync("http://lan-llm.local:8080", allowPrivateNetwork: false);
        Assert.False(lanDenied.IsAllowed);
        Assert.Equal("SELF_HOSTED_PRIVATE_NETWORK_BLOCKED", lanDenied.ErrorCode);

        var lanAllowed = await validator.ValidateDestinationAsync("http://lan-llm.local:8080", allowPrivateNetwork: true);
        Assert.True(lanAllowed.IsAllowed);

        // Public host allowed.
        var pubAllowed = await validator.ValidateDestinationAsync("https://public-llm.example", allowPrivateNetwork: false);
        Assert.True(pubAllowed.IsAllowed);

        // Embedded userinfo & non-HTTP schemes rejected.
        var userInfo = await validator.ValidateDestinationAsync("https://user:pass@public-llm.example", allowPrivateNetwork: false);
        Assert.False(userInfo.IsAllowed);
        Assert.Equal("SELF_HOSTED_URL_EMBEDDED_CREDENTIALS", userInfo.ErrorCode);

        var badScheme = await validator.ValidateDestinationAsync("file:///etc/passwd", allowPrivateNetwork: true);
        Assert.False(badScheme.IsAllowed);
        Assert.Equal("SELF_HOSTED_URL_INVALID_SCHEME", badScheme.ErrorCode);
    }

    /// <summary>
    /// End-to-end integration test covering profile creation, encrypted API key storage (zero plaintext in DB/API),
    /// credential isolation between two profiles, 0/multiple/single model discovery, auth failure, redirect SSRF block,
    /// dynamic provider activation without restart, real inference via <c>/api/inference/chat</c>, and clean disconnect.
    /// </summary>
    [Fact]
    public async Task EndToEnd_SelfHostedLifecycle_ModelDiscovery_CredentialIsolation_AndDynamicInferenceRouting()
    {
        var rootEmail = "root-selfhosted@automaui.local";
        const string keyProfileA = "SELFHOSTED_SECRET_KEY_PROFILE_A_111";
        const string keyProfileB = "SELFHOSTED_SECRET_KEY_PROFILE_B_222";

        var capturedAuthHeaders = new List<(string Host, string? Auth)>();
        var currentBehavior = "single-model";

        var stubHandler = new StubHttpMessageHandler((request, _) =>
        {
            capturedAuthHeaders.Add((request.RequestUri!.Host, request.Headers.Authorization?.ToString()));

            if (request.RequestUri.Host == "redirect.example")
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("http://169.254.169.254/latest/meta-data/");
                return Task.FromResult(redirect);
            }

            if (request.RequestUri.AbsolutePath.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
            {
                if (currentBehavior == "auth-fail")
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
                }

                if (currentBehavior == "zero-models")
                {
                    return Task.FromResult(JsonResponse("""{"object":"list","data":[]}"""));
                }

                if (currentBehavior == "multi-models")
                {
                    return Task.FromResult(JsonResponse("""{"object":"list","data":[{"id":"llama3-8b"},{"id":"qwen2.5-7b"}]}"""));
                }

                // Require matching Bearer key per host to prove credential isolation!
                var expectedKey = request.RequestUri.Host == "profile-a.example" ? keyProfileA : keyProfileB;
                if (request.Headers.Authorization?.Parameter != expectedKey)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
                }

                var modelId = request.RequestUri.Host == "profile-a.example" ? "qwen2.5-1.5b-instruct" : "mistral-7b-instruct";
                return Task.FromResult(JsonResponse($$"""{"object":"list","data":[{"id":"{{modelId}}"}]}"""));
            }

            if (request.RequestUri.AbsolutePath.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal($"Bearer {keyProfileA}", request.Headers.Authorization?.ToString());
                return Task.FromResult(JsonResponse("""
                {
                    "id": "chatcmpl-selfhosted-1",
                    "model": "qwen2.5-1.5b-instruct",
                    "choices": [
                        {
                            "index": 0,
                            "message": { "role": "assistant", "content": "{\"reply\":\"Hello from self-hosted llama.cpp!\"}" }
                        }
                    ]
                }
                """));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        await using var factory = new TestServerFactory(
            environmentName: "Development",
            configurationOverrides: new Dictionary<string, string?>
            {
                ["BootstrapAdmin:SeedUserEmail"] = rootEmail,
                ["Jwt:SigningKey"] = "unit-test-signing-key-at-least-32-chars-long-009",
                ["Inference:Enabled"] = "false"
            },
            enforceRealAuth: true);

        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<ISelfHostedEndpointValidator>(
                    new SsrfSafeSelfHostedEndpointValidator(
                        new StubHostAddressResolver(new Dictionary<string, IPAddress[]>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["profile-a.example"] = [IPAddress.Parse("93.184.216.34")],
                            ["profile-b.example"] = [IPAddress.Parse("93.184.216.35")],
                            ["redirect.example"] = [IPAddress.Parse("93.184.216.36")]
                        }))));

                services.AddHttpClient(OpenAiCompatibleHttpInferenceProvider.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => stubHandler);
            });
        });

        using var client = customFactory.CreateClient();
        await AuthenticateAsRootAsync(client, factory, rootEmail);

        // 1. Create Profile A and Profile B with distinct API keys.
        var createA = await client.PostAsJsonAsync("/api/v1/inference/self-hosted", new
        {
            name = "Workstation llama.cpp",
            backendKind = "LlamaCpp",
            baseUrl = "https://profile-a.example:8080",
            allowPrivateNetwork = false,
            requiresApiKey = true,
            apiKey = keyProfileA
        });
        Assert.Equal(HttpStatusCode.Created, createA.StatusCode);
        var createARaw = await createA.Content.ReadAsStringAsync();
        Assert.DoesNotContain(keyProfileA, createARaw, StringComparison.Ordinal);
        var profileA = JsonSerializer.Deserialize<SelfHostedProfileDto>(createARaw, JsonOptions)!;
        Assert.True(profileA.HasApiKeyConfigured);
        Assert.False(profileA.CanConnect);
        Assert.Null(profileA.DiscoveredModelId);

        var createB = await client.PostAsJsonAsync("/api/v1/inference/self-hosted", new
        {
            name = "Lab vLLM",
            backendKind = "Vllm",
            baseUrl = "https://profile-b.example:8000/v1",
            allowPrivateNetwork = false,
            requiresApiKey = true,
            apiKey = keyProfileB
        });
        Assert.Equal(HttpStatusCode.Created, createB.StatusCode);
        var profileB = (await createB.Content.ReadFromJsonAsync<SelfHostedProfileDto>(JsonOptions))!;

        // Verify zero plaintext API key in SQLite tables!
        using (var scope = customFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AutoMauiDbContext>();
            var rawSecrets = await db.EncryptedSecrets.Select(static s => s.EncryptedValue).ToListAsync();
            Assert.All(rawSecrets, enc =>
            {
                Assert.DoesNotContain(keyProfileA, enc, StringComparison.Ordinal);
                Assert.DoesNotContain(keyProfileB, enc, StringComparison.Ordinal);
            });
        }

        // 2. Unvalidated profile CANNOT be connected (HTTP 409 Conflict).
        var prematureConnect = await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/connect", null);
        Assert.Equal(HttpStatusCode.Conflict, prematureConnect.StatusCode);

        // 3. Zero models -> SELF_HOSTED_NO_MODELS_FOUND.
        currentBehavior = "zero-models";
        var zeroVal = await (await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.False(zeroVal!.IsValid);
        Assert.Equal("SELF_HOSTED_NO_MODELS_FOUND", zeroVal.ErrorCode);

        // 4. Multiple models -> SELF_HOSTED_MULTIPLE_MODELS_FOUND.
        currentBehavior = "multi-models";
        var multiVal = await (await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.False(multiVal!.IsValid);
        Assert.Equal("SELF_HOSTED_MULTIPLE_MODELS_FOUND", multiVal.ErrorCode);
        Assert.Equal(2, multiVal.DiscoveredModelCount);

        // 5. Auth failure -> SELF_HOSTED_AUTH_FAILED.
        currentBehavior = "auth-fail";
        var authVal = await (await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.False(authVal!.IsValid);
        Assert.Equal("SELF_HOSTED_AUTH_FAILED", authVal.ErrorCode);

        // 6. Single model discovery succeeds for BOTH Profile A and Profile B with isolated credentials!
        currentBehavior = "single-model";
        var valA = await (await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.True(valA!.IsValid);
        Assert.Equal("qwen2.5-1.5b-instruct", valA.DiscoveredModelId);

        var valB = await (await client.PostAsync($"/api/v1/inference/self-hosted/{profileB.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.True(valB!.IsValid);
        Assert.Equal("mistral-7b-instruct", valB.DiscoveredModelId);

        // 7. Redirect SSRF protection blocks HTTP 302.
        var createRedirect = await client.PostAsJsonAsync("/api/v1/inference/self-hosted", new
        {
            name = "Redirect Test",
            backendKind = "OpenAiCompatible",
            baseUrl = "https://redirect.example",
            allowPrivateNetwork = false,
            requiresApiKey = false
        });
        var redirectProfile = (await createRedirect.Content.ReadFromJsonAsync<SelfHostedProfileDto>(JsonOptions))!;
        var redirectVal = await (await client.PostAsync($"/api/v1/inference/self-hosted/{redirectProfile.Id:D}/validate", null))
            .Content.ReadFromJsonAsync<SelfHostedValidationResult>(JsonOptions);
        Assert.False(redirectVal!.IsValid);
        Assert.Equal("SELF_HOSTED_REDIRECT_BLOCKED", redirectVal.ErrorCode);

        // 8. Dynamically activate Profile A WITHOUT server restart -> /api/inference/status & /api/inference/chat use SelfHosted!
        var connectResp = await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/connect", null);
        connectResp.EnsureSuccessStatusCode();

        var statusResp = await client.GetAsync("/api/inference/status");
        statusResp.EnsureSuccessStatusCode();
        var statusJson = await statusResp.Content.ReadAsStringAsync();
        Assert.Contains("SelfHosted", statusJson, StringComparison.Ordinal);
        Assert.Contains("qwen2.5-1.5b-instruct", statusJson, StringComparison.Ordinal);

        var chatResp = await client.PostAsJsonAsync("/api/inference/chat", new { prompt = "Say hello" });
        chatResp.EnsureSuccessStatusCode();
        var chatBody = await chatResp.Content.ReadAsStringAsync();
        Assert.Contains("Hello from self-hosted llama.cpp!", chatBody, StringComparison.Ordinal);
        Assert.DoesNotContain(keyProfileA, chatBody, StringComparison.Ordinal);

        // 9. Disconnect Profile A -> returns cleanly to baseline Disabled provider without restart.
        var disconnectResp = await client.PostAsync($"/api/v1/inference/self-hosted/{profileA.Id:D}/disconnect", null);
        disconnectResp.EnsureSuccessStatusCode();

        var statusAfterDisconnect = await (await client.GetAsync("/api/inference/status")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("SelfHosted", statusAfterDisconnect, StringComparison.Ordinal);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static async Task AuthenticateAsRootAsync(HttpClient client, TestServerFactory factory, string rootEmail)
    {
        var bootstrapEmail = factory.EmailSender.SentEmails.Single(
            e => e.TemplateKind == EmailTemplateKind.BootstrapAdminTemporaryPassword);
        var tempPassword = TempPasswordRegex().Match(bootstrapEmail.PlainTextBody).Groups[1].Value;

        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new { email = rootEmail, password = tempPassword });
        loginResp.EnsureSuccessStatusCode();
        var outcome = await loginResp.Content.ReadFromJsonAsync<LoginOutcome>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outcome!.Token!.AccessToken);
    }
}
