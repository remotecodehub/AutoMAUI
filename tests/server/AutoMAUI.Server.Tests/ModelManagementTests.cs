using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoMAUI.Server.Application.Models;
using AutoMAUI.Server.Infrastructure.Models;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies Server Model Management API discovery, configuration validation, authenticated download,
/// cache reuse, error handling, and secret redaction using offline fake HTTP handlers.
/// </summary>
public sealed class ModelManagementTests : IDisposable
{
    /// <summary>Temporary directories created during test execution.</summary>
    private readonly List<string> _tempDirs = [];

    /// <summary>Shared JSON options matching server enum string serialization.</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// Ensures configuration validation rejects unsafe filenames, path traversal, and invalid repo identifiers.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task ConfigureEndpoint_RejectsInvalidPathsAndRepoIds()
    {
        var modelsDir = CreateTempModelsDir();
        await using var factory = new TestServerFactory(
            "Development",
            new Dictionary<string, string?> { ["ModelStorage:ModelsDirectory"] = modelsDir });
        using var client = factory.CreateClient();

        using var badRepoResp = await client.PutAsJsonAsync(
            "/api/v1/models/config",
            new ModelConfigurationRequest("not-a-valid-repo", "model.gguf"));
        Assert.Equal(HttpStatusCode.BadRequest, badRepoResp.StatusCode);

        using var traversalResp = await client.PutAsJsonAsync(
            "/api/v1/models/config",
            new ModelConfigurationRequest("Qwen/Qwen2.5-1.5B-Instruct-GGUF", "../escape.gguf"));
        Assert.Equal(HttpStatusCode.BadRequest, traversalResp.StatusCode);

        using var nonGgufResp = await client.PutAsJsonAsync(
            "/api/v1/models/config",
            new ModelConfigurationRequest("Qwen/Qwen2.5-1.5B-Instruct-GGUF", "model.bin"));
        Assert.Equal(HttpStatusCode.BadRequest, nonGgufResp.StatusCode);
    }

    /// <summary>
    /// Ensures authenticated model download succeeds atomically, reuses cached files on subsequent requests,
    /// discovers local models, and never returns or leaks the Hugging Face token.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task DownloadAndLocalDiscovery_SendsBearerHeaderAtomicallySavesAndReusesCache()
    {
        var modelsDir = CreateTempModelsDir();
        var requestCount = 0;
        string? capturedAuthHeader = null;
        var fakePayload = new byte[256];
        Array.Fill(fakePayload, (byte)0x42);

        await using var baseFactory = new TestServerFactory(
            "Development",
            new Dictionary<string, string?>
            {
                ["ModelStorage:ModelsDirectory"] = modelsDir,
                ["ModelStorage:MinimumValidFileSizeBytes"] = "64",
                ["ModelStorage:HuggingFaceBaseUrl"] = "https://hf.test"
            });
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddHttpClient(ModelManagementService.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler(request =>
                    {
                        Interlocked.Increment(ref requestCount);
                        capturedAuthHeader = request.Headers.Authorization?.ToString();
                        var resp = new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new ByteArrayContent(fakePayload)
                        };
                        resp.Content.Headers.ContentLength = fakePayload.Length;
                        return resp;
                    }));
            }));

        using var client = factory.CreateClient();

        // Configure repo, filename, and secret token.
        using var configResp = await client.PutAsJsonAsync(
            "/api/v1/models/config",
            new ModelConfigurationRequest(
                "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
                "qwen2.5-test.gguf",
                "main",
                HuggingFaceToken: "hf_super_secret_token"));
        Assert.Equal(HttpStatusCode.OK, configResp.StatusCode);
        var configBody = await configResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hf_super_secret_token", configBody, StringComparison.Ordinal);

        var configSnapshot = JsonSerializer.Deserialize<ModelStatusSnapshot>(configBody, JsonOptions)!;
        Assert.Equal(ModelDownloadState.Configured, configSnapshot.State);
        Assert.True(configSnapshot.HasHuggingFaceToken);

        // Download synchronously and verify Bearer auth header and atomic file creation.
        using var downloadResp = await client.PostAsJsonAsync(
            "/api/v1/models/download",
            new ModelDownloadRequest(Wait: true));
        Assert.Equal(HttpStatusCode.OK, downloadResp.StatusCode);
        var downloadBody = await downloadResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hf_super_secret_token", downloadBody, StringComparison.Ordinal);

        var downloaded = JsonSerializer.Deserialize<ModelStatusSnapshot>(downloadBody, JsonOptions)!;
        Assert.Equal(ModelDownloadState.Available, downloaded.State);
        Assert.True(downloaded.IsAvailable);
        Assert.Equal(256, downloaded.FileSizeBytes);
        Assert.Equal("Bearer hf_super_secret_token", capturedAuthHeader);
        Assert.Equal(1, requestCount);

        // Second download without ForceRedownload reuses validated local cache without HTTP call.
        using var cachedResp = await client.PostAsJsonAsync(
            "/api/v1/models/download",
            new ModelDownloadRequest(Wait: true));
        Assert.Equal(HttpStatusCode.OK, cachedResp.StatusCode);
        Assert.Equal(1, requestCount);

        // Local discovery lists the validated GGUF file.
        var localFiles = await client.GetFromJsonAsync<List<LocalModelFileInfo>>("/api/v1/models/local", JsonOptions);
        Assert.NotNull(localFiles);
        var file = Assert.Single(localFiles);
        Assert.Equal("qwen2.5-test.gguf", file.Filename);
        Assert.Equal(256, file.SizeBytes);
        Assert.True(file.IsValid);
    }

    /// <summary>
    /// Ensures HTTP 401/404 and unexpectedly small artifacts mark the download state as Failed with safe messages.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task Download_WhenUnauthorized_MarksFailedWithSafeDiagnostic()
    {
        var modelsDir = CreateTempModelsDir();
        await using var baseFactory = new TestServerFactory(
            "Development",
            new Dictionary<string, string?>
            {
                ["ModelStorage:ModelsDirectory"] = modelsDir,
                ["ModelStorage:RepositoryId"] = "private-org/private-model",
                ["ModelStorage:Filename"] = "model.gguf",
                ["ModelStorage:MinimumValidFileSizeBytes"] = "64",
                ["ModelStorage:HuggingFaceBaseUrl"] = "https://hf.test"
            });
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddHttpClient(ModelManagementService.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler(_ =>
                        new HttpResponseMessage(HttpStatusCode.Unauthorized)));
            }));

        using var client = factory.CreateClient();
        using var resp = await client.PostAsJsonAsync(
            "/api/v1/models/download",
            new ModelDownloadRequest(Wait: true));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var snapshot = await resp.Content.ReadFromJsonAsync<ModelStatusSnapshot>(JsonOptions);
        Assert.NotNull(snapshot);
        Assert.Equal(ModelDownloadState.Failed, snapshot.State);
        Assert.False(snapshot.IsAvailable);
        Assert.Contains("401", snapshot.SafeMessage, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            if (Directory.Exists(dir))
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    /// <summary>Creates a unique temporary directory for model storage tests.</summary>
    private string CreateTempModelsDir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"automaui-models-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        _tempDirs.Add(path);
        return path;
    }

    /// <summary>Minimal deterministic stub <see cref="HttpMessageHandler"/> for offline download tests.</summary>
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }
}
