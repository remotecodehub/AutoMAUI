using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;
using AutoMAUI.Client.Core.Api.Serialization;
using AutoMAUI.Client.Core.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies typed Core API clients, authentication token propagation, 401 expiration handling,
/// setup status, API keys, multi-account provider profiles, Colab provisioning, and model management.
/// </summary>
public sealed class AuthProfilesAndProvisioningCoreTests
{
    private static readonly ServerApiOptions Options = new() { BaseAddress = "http://192.168.3.2:5055/" };

    /// <summary>
    /// Verifies <see cref="AuthenticatedServerHttpHandler"/> attaches Bearer tokens and marks the session expired on HTTP 401.
    /// </summary>
    [Fact]
    public async Task AuthenticatedHandler_AttachesBearerTokenAndMarksExpiredOn401()
    {
        var store = new InMemorySecretStore(isSupported: true);
        var session = new AuthSessionService(store);
        await session.SetTokenAsync(new AuthTokenResult(
            "jwt-secret-token",
            "Bearer",
            DateTimeOffset.UtcNow.AddHours(1),
            "u1",
            "admin@automaui.local",
            ["Root"],
            ["configuration.read"],
            MustChangePassword: false));

        string? observedAuth = null;
        var handler = new AuthenticatedServerHttpHandler(session)
        {
            InnerHandler = new StubHttpMessageHandler((req, _) =>
            {
                observedAuth = req.Headers.Authorization?.ToString();
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            })
        };

        using var http = new HttpClient(handler) { BaseAddress = new Uri(Options.BaseAddress!) };
        var setupClient = new SetupApiClient(http, Options);

        var result = await setupClient.GetStatusAsync();

        Assert.Equal("Bearer jwt-secret-token", observedAuth);
        Assert.False(result.IsSuccess);
        Assert.Equal(ApiErrorKind.Unauthorized, result.Error!.Kind);
        Assert.True(session.IsSessionExpired);
        Assert.False(session.IsAuthenticated);
    }

    /// <summary>
    /// Verifies <see cref="ProviderProfilesApiClient"/> routes, multiple profiles per provider, validation, and 204 deletion.
    /// </summary>
    [Fact]
    public async Task ProviderProfilesApiClient_SupportsMultiAccountCrudValidationAnd204Delete()
    {
        var profileA = Guid.NewGuid();
        var profileB = Guid.NewGuid();
        var seenRoutes = new List<string>();

        using var http = new HttpClient(new StubHttpMessageHandler((req, _) =>
        {
            seenRoutes.Add($"{req.Method} {req.RequestUri!.PathAndQuery}");
            var path = req.RequestUri.PathAndQuery;

            if (req.Method == HttpMethod.Get && path.StartsWith("/api/v1/provider-profiles?provider=GoogleColab", StringComparison.Ordinal))
            {
                var list = new ProviderProfileListResponse(
                [
                    new ProviderAccountProfileResponse(profileA, ComputeProviderKind.GoogleColab, "Colab Personal", "personal@gmail.com", true, true, "{}", "env:COLAB_PERSONAL", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null),
                    new ProviderAccountProfileResponse(profileB, ComputeProviderKind.GoogleColab, "Colab Work", "work@gmail.com", true, false, "{}", "env:COLAB_WORK", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null)
                ], 2);
                return Task.FromResult(JsonResponse(list));
            }

            if (req.Method == HttpMethod.Post && path == "/api/v1/provider-profiles")
            {
                return Task.FromResult(JsonResponse(
                    new ProviderAccountProfileResponse(profileA, ComputeProviderKind.GoogleColab, "Colab Personal", "personal@gmail.com", true, true, "{}", "env:COLAB_PERSONAL", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null),
                    HttpStatusCode.Created));
            }

            if (req.Method == HttpMethod.Post && path.EndsWith("/validate", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(new ProviderProfileValidationResult(
                    profileA, ComputeProviderKind.GoogleColab, "Colab Personal", true, true, "External secret reference resolved.", DateTimeOffset.UtcNow)));
            }

            if (req.Method == HttpMethod.Post && path.EndsWith("/set-default", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(
                    new ProviderAccountProfileResponse(profileB, ComputeProviderKind.GoogleColab, "Colab Work", "work@gmail.com", true, true, "{}", "env:COLAB_WORK", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null)));
            }

            if (req.Method == HttpMethod.Delete)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }))
        { BaseAddress = new Uri(Options.BaseAddress!) };

        var client = new ProviderProfilesApiClient(http, Options);

        var created = await client.CreateAsync(new CreateProviderProfileRequest(
            ComputeProviderKind.GoogleColab, "Colab Personal", "personal@gmail.com", "env:COLAB_PERSONAL", "{}", true, true));
        Assert.True(created.IsSuccess);

        var listed = await client.ListAsync(ComputeProviderKind.GoogleColab);
        Assert.True(listed.IsSuccess);
        Assert.Equal(2, listed.Value!.Count);

        var validated = await client.ValidateAsync(profileA);
        Assert.True(validated.IsSuccess);
        Assert.True(validated.Value!.SecretReferencePresent);

        var defaulted = await client.SetDefaultAsync(profileB);
        Assert.True(defaulted.IsSuccess);
        Assert.True(defaulted.Value!.IsDefault);

        var deleted = await client.DeleteAsync(profileA);
        Assert.True(deleted.IsSuccess);
        Assert.True(deleted.Value);
    }

    /// <summary>
    /// Verifies <see cref="ProvisioningApiClient"/> lists providers, submits <c>ProviderProfileId</c> for Colab, and reads Colab status.
    /// </summary>
    [Fact]
    public async Task ProvisioningApiClient_ListsProvidersSubmitsColabProfileIdAndReadsColabStatus()
    {
        var profileId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        string? capturedBody = null;

        using var http = new HttpClient(new StubHttpMessageHandler(async (req, ct) =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (req.Method == HttpMethod.Get && path == "/api/v1/provision/providers")
            {
                return JsonResponse(new[]
                {
                    new ComputeProviderCapabilityMetadata(
                        ComputeProviderKind.GoogleColab, "Google Colab", "FreeQuotaLimited", "InteractiveNotebook",
                        true, true, true, true, true, ["Quota-limited free tier"])
                });
            }

            if (req.Method == HttpMethod.Post && path == "/api/v1/provision")
            {
                capturedBody = await req.Content!.ReadAsStringAsync(ct);
                return JsonResponse(new ProvisionedInstanceResponse(
                    instanceId, ComputeProviderKind.GoogleColab, "colab-res-1", "inference",
                    "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen.gguf", "main", "T4", 1, 16, 4096, -1,
                    ProvisioningLifecycleState.ExecutingNotebook, null, TunnelMode.CloudflareQuickTunnel, null,
                    "session-acc-2", "Running", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null, null, null,
                    false, true, true, null, null, null, null, null, profileId), HttpStatusCode.Created);
            }

            if (req.Method == HttpMethod.Get && path == $"/api/v1/provision/instances/{instanceId:D}/colab")
            {
                return JsonResponse(new ColabNotebookStatusResponse(
                    instanceId, true, ProvisioningLifecycleState.Ready, "https://abc.trycloudflare.com", "https://abc.trycloudflare.com", "Running", "Colab session healthy."));
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }))
        { BaseAddress = new Uri(Options.BaseAddress!) };

        var client = new ProvisioningApiClient(http, Options);

        var providers = await client.ListProvidersAsync();
        Assert.True(providers.IsSuccess);
        Assert.Contains(providers.Value!, p => p.Provider == ComputeProviderKind.GoogleColab);

        var provisioned = await client.ProvisionAsync(new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.GoogleColab,
            ProviderProfileId = profileId,
            ColabSessionName = "session-acc-2"
        });
        Assert.True(provisioned.IsSuccess);
        Assert.Equal(profileId, provisioned.Value!.ProviderProfileId);
        Assert.Contains(profileId.ToString("D"), capturedBody!, StringComparison.OrdinalIgnoreCase);

        var colabStatus = await client.GetColabStatusAsync(instanceId);
        Assert.True(colabStatus.IsSuccess);
        Assert.True(colabStatus.Value!.IsReachable);
    }

    /// <summary>
    /// Verifies <see cref="ApiKeysApiClient"/>, <see cref="SetupApiClient"/>, and <see cref="ModelsApiClient"/> routes and DTO deserialization.
    /// </summary>
    [Fact]
    public async Task SetupApiKeysAndModelsClients_DeserializeExpectedContracts()
    {
        var keyId = Guid.NewGuid();
        using var http = new HttpClient(new StubHttpMessageHandler((req, _) =>
        {
            var path = req.RequestUri!.PathAndQuery;
            if (path == "/api/v1/setup/status")
            {
                return Task.FromResult(JsonResponse(new SetupStatusReport(
                    "Development", 10, 15, 7, 8, false, DateTimeOffset.UtcNow,
                    [new SetupStageStatus(1, "root_password", "Change Root Password", false, true, "Pending", "Change default password.")])));
            }

            if (path == "/api/v1/api-keys" && req.Method == HttpMethod.Post)
            {
                return Task.FromResult(JsonResponse(new ApiKeyCreationResult(
                    new ApiKeyMetadata(keyId, "CI Key", "amk_1234", "u1", ["configuration.read"], DateTimeOffset.UtcNow, null, null, null, true),
                    "amk_1234_secret_once"), HttpStatusCode.Created));
            }

            if (path == "/api/v1/models/status")
            {
                return Task.FromResult(JsonResponse(new ModelStatusSnapshot(
                    ModelDownloadState.Available, "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen.gguf", "main", "/models", "/models/qwen.gguf",
                    true, true, 1024, 1024, 1024, 100.0, true, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Model ready.")));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }))
        { BaseAddress = new Uri(Options.BaseAddress!) };

        var setup = await new SetupApiClient(http, Options).GetStatusAsync();
        Assert.True(setup.IsSuccess);
        Assert.Equal(15, setup.Value!.TotalStages);

        var createdKey = await new ApiKeysApiClient(http, Options).CreateAsync(new CreateApiKeyRequest("CI Key", ["configuration.read"]));
        Assert.True(createdKey.IsSuccess);
        Assert.Equal("amk_1234_secret_once", createdKey.Value!.PlaintextKey);

        var modelStatus = await new ModelsApiClient(http, Options).GetStatusAsync();
        Assert.True(modelStatus.IsSuccess);
        Assert.Equal(ModelDownloadState.Available, modelStatus.Value!.State);
    }

    private static HttpResponseMessage JsonResponse<T>(T value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(value, options: ServerApiJson.DefaultOptions) };
}
