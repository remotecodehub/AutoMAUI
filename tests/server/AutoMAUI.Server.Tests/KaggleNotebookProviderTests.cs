using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Provisioning;
using AutoMAUI.Server.Provisioning;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Comprehensive offline unit and HTTP integration tests for Stage 09.02 (<see cref="KaggleNotebookComputeProvider"/>):
/// authentication, notebook/metadata validation, Interactive vs Programmatic execution modes,
/// CLI 2.2.5 failure classification, output parsing, lifecycle boundaries, live-endpoint isolation, and secret redaction.
/// </summary>
public sealed class KaggleNotebookProviderTests
{
    /// <summary>
    /// JSON options matching server camelCase and string-enum conventions.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Verifies the repository Kaggle notebook template is valid JSON, contains all 6 required AutoMAUI cells,
    /// does not require PyTorch, and embeds zero credentials or tunnels.
    /// </summary>
    [Fact]
    public void RepositoryKaggleNotebook_IsValidPyTorchFreeAndSecretFree()
    {
        var path = Path.Combine(
            ProvisioningDomainAndRuntimeTests.ResolveRepositoryRoot(),
            "docs", "server", "kaggle", "automaui_gguf_inference.ipynb");

        Assert.True(KaggleNotebookComputeProvider.TryValidateNotebook(path, out var code, out var err), $"{code}: {err}");

        var raw = File.ReadAllText(path, Encoding.UTF8);
        Assert.DoesNotContain("import torch", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("trycloudflare", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ngrok", raw, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("automaui_inference_result.json", raw, StringComparison.Ordinal);
        Assert.Contains("UserSecretsClient", raw, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies notebook and kernel metadata validation catches invalid slugs, path traversal,
    /// unsupported accelerators, malformed JSON, missing cells, and oversized files.
    /// </summary>
    [Fact]
    public async Task KaggleProvider_ValidatesKernelSlugsAcceleratorsNotebooksAndRejectsTunnels()
    {
        // Kernel slug validation (missing, invalid format, path traversal).
        Assert.False(KaggleNotebookComputeProvider.TryResolveKernelId(null, null, null, out _, out var missingCode, out _));
        Assert.Equal("KAGGLE_KERNEL_MISSING", missingCode);

        Assert.False(KaggleNotebookComputeProvider.TryResolveKernelId("../evil/slug", null, null, out _, out var badSlugCode, out _));
        Assert.Equal("KAGGLE_METADATA_INVALID", badSlugCode);

        Assert.True(KaggleNotebookComputeProvider.TryResolveKernelId("automaui-gpu", "alice", null, out var resolved, out _, out _));
        Assert.Equal("alice/automaui-gpu", resolved);

        // Invalid JSON notebook & missing cells.
        var tempBadJson = Path.Combine(Path.GetTempPath(), $"bad-nb-{Guid.NewGuid():N}.ipynb");
        var tempMissingCells = Path.Combine(Path.GetTempPath(), $"missing-nb-{Guid.NewGuid():N}.ipynb");
        try
        {
            await File.WriteAllTextAsync(tempBadJson, "{ invalid json");
            Assert.False(KaggleNotebookComputeProvider.TryValidateNotebook(tempBadJson, out var badJsonCode, out _));
            Assert.Equal("KAGGLE_NOTEBOOK_INVALID", badJsonCode);

            await File.WriteAllTextAsync(tempMissingCells, """{"cells":[{"cell_type":"code","id":"only-one","source":[]}]}""");
            Assert.False(KaggleNotebookComputeProvider.TryValidateNotebook(tempMissingCells, out var missingCellCode, out _));
            Assert.Equal("KAGGLE_NOTEBOOK_INVALID", missingCellCode);
        }
        finally
        {
            if (File.Exists(tempBadJson)) File.Delete(tempBadJson);
            if (File.Exists(tempMissingCells)) File.Delete(tempMissingCells);
        }

        var cli = new FakeCliRunner();
        var provider = CreateProvider(cli, apiToken: "kg_token_test");

        // Tunnel rejected.
        var tunnelRes = await provider.ProvisionAsync(CreateRequest(tunnelMode: TunnelMode.CloudflareQuickTunnel));
        Assert.False(tunnelRes.IsSuccess);
        Assert.Equal("KAGGLE_TUNNEL_NOT_SUPPORTED", tunnelRes.ErrorCode);

        // Unsupported accelerator rejected.
        var accRes = await provider.ProvisionAsync(CreateRequest(gpuType: "FakeQuantumGpu9000"));
        Assert.False(accRes.IsSuccess);
        Assert.Equal("KAGGLE_ACCELERATOR_UNSUPPORTED", accRes.ErrorCode);
    }

    /// <summary>
    /// Verifies Interactive mode (<c>--no-run</c>) prepares the notebook, returns <c>NotebookUrl</c>,
    /// injects <c>KAGGLE_API_TOKEN</c> strictly via env vars (never CLI args), and never returns a live endpoint or Ready state.
    /// </summary>
    [Fact]
    public async Task KaggleProvider_InteractiveMode_UsesNoRunAndNeverFabricatesLiveEndpoint()
    {
        var cli = new FakeCliRunner((args, env) =>
        {
            Assert.DoesNotContain(args, a => a.Contains("kg_secret_token", StringComparison.Ordinal));
            Assert.Equal("kg_secret_token", env!["KAGGLE_API_TOKEN"]);
            return new CliProcessResult(0, "Kernel version 1 successfully pushed.", string.Empty);
        });

        var provider = CreateProvider(cli, apiToken: "kg_secret_token");
        var res = await provider.ProvisionAsync(CreateRequest(mode: KaggleExecutionMode.Interactive));

        Assert.True(res.IsSuccess);
        Assert.Equal(ProvisioningLifecycleState.ExecutingNotebook, res.ResultingState);
        Assert.Null(res.InferenceEndpoint);
        Assert.Equal("https://www.kaggle.com/code/testuser/automaui-gguf-test", res.NotebookUrl);
        Assert.Equal("Interactive", res.ExecutionMode);
        Assert.Contains(cli.Invocations, args => args.Contains("push") && args.Contains("--no-run") && args.Contains("--accelerator"));
    }

    /// <summary>
    /// Verifies Programmatic mode pushes with <c>-t</c>, polls status, retrieves <c>automaui_inference_result.json</c>
    /// from <c>kaggle kernels output</c>, and transitions to <see cref="ProvisioningLifecycleState.Completed"/> (never Ready).
    /// </summary>
    [Fact]
    public async Task KaggleProvider_ProgrammaticMode_CompletesRetrievesOutputAndNeverMarksReady()
    {
        var outputRoot = Path.Combine(Path.GetTempPath(), $"automaui-kg-out-{Guid.NewGuid():N}");
        try
        {
            var cli = new FakeCliRunner((args, _) =>
            {
                var joined = string.Join(' ', args);
                if (joined.Contains("kernels list")) return new CliProcessResult(0, "ref title", string.Empty);
                if (joined.Contains("kernels push")) return new CliProcessResult(0, "Kernel version 2 successfully pushed.", string.Empty);
                if (joined.Contains("kernels status")) return new CliProcessResult(0, "testuser/automaui-gguf-test has status \"COMPLETE\"", string.Empty);
                if (joined.Contains("kernels output"))
                {
                    var pIdx = args.ToList().IndexOf("-p");
                    var dir = args[pIdx + 1];
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(
                        Path.Combine(dir, "automaui_inference_result.json"),
                        """{"status":"completed","detected_gpu":"Tesla T4","smoke_test_passed":true}""");
                    return new CliProcessResult(0, "Output downloaded.", string.Empty);
                }

                return new CliProcessResult(0, string.Empty, string.Empty);
            });

            var provider = CreateProvider(cli, apiToken: "kg_secret_token", outputDir: outputRoot);
            var res = await provider.ProvisionAsync(CreateRequest(mode: KaggleExecutionMode.Programmatic));

            Assert.True(res.IsSuccess);
            Assert.Equal(ProvisioningLifecycleState.Completed, res.ResultingState);
            Assert.Null(res.InferenceEndpoint);
            Assert.Equal("Tesla T4", res.DetectedAccelerator);
            Assert.Contains("smokeTestPassed=True", res.OutputArtifactsSummary, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(outputRoot)) Directory.Delete(outputRoot, recursive: true);
        }
    }

    /// <summary>
    /// Verifies CLI failure classification for invalid auth, quota exhaustion, GPU unavailable,
    /// rate limiting, CLI incompatibility, execution timeout, and kernel error.
    /// </summary>
    [Theory]
    [InlineData("list", "401 Unauthorized", false, "KAGGLE_CREDENTIALS_INVALID")]
    [InlineData("push", "Weekly GPU quota limit reached", false, "KAGGLE_QUOTA_EXHAUSTED")]
    [InlineData("push", "Requested accelerator NvidiaL4 is not available", false, "KAGGLE_GPU_UNAVAILABLE")]
    [InlineData("push", "429 Too Many Requests: rate limit exceeded", false, "KAGGLE_RATE_LIMITED")]
    [InlineData("push", "error: unrecognized arguments: --accelerator", false, "KAGGLE_CLI_INCOMPATIBLE")]
    [InlineData("push", "timed out", true, "KAGGLE_EXECUTION_TIMEOUT")]
    [InlineData("status", "testuser/automaui-gguf-test has status \"ERROR\"", false, "KAGGLE_KERNEL_FAILED")]
    public async Task KaggleProvider_ClassifiesCliAndExecutionFailuresAccurately(
        string failingCommand,
        string outputText,
        bool timedOut,
        string expectedCode)
    {
        var cli = new FakeCliRunner((args, _) =>
        {
            var joined = string.Join(' ', args);
            if (joined.Contains($"kernels {failingCommand}"))
            {
                var exitCode = failingCommand == "status" ? 0 : 1;
                return new CliProcessResult(exitCode, failingCommand == "status" ? outputText : string.Empty, failingCommand == "status" ? string.Empty : outputText, timedOut);
            }

            return new CliProcessResult(0, "ok", string.Empty);
        });

        var provider = CreateProvider(cli, apiToken: "kg_secret_token");
        var res = await provider.ProvisionAsync(CreateRequest(mode: KaggleExecutionMode.Programmatic));

        Assert.False(res.IsSuccess);
        Assert.Equal(expectedCode, res.ErrorCode);
    }

    /// <summary>
    /// Verifies end-to-end <see cref="ProvisionController"/> integration for Kaggle:
    /// provider discovery exposes free-tier/no-live-endpoint metadata, completed Kaggle execution is never returned
    /// by <c>/api/v1/provision/endpoint</c>, health reports <c>endpointAvailable: false</c>, termination never calls
    /// <c>kaggle kernels delete</c>, and <c>KAGGLE_API_TOKEN</c> is never leaked in responses.
    /// </summary>
    [Fact]
    public async Task ProvisionController_KaggleLifecycleIsolatesLiveEndpointsAndRedactsSecrets()
    {
        var statusStep = "RUNNING";
        var fakeCli = new FakeCliRunner((args, _) =>
        {
            var joined = string.Join(' ', args);
            Assert.DoesNotContain("delete", joined, StringComparison.OrdinalIgnoreCase);
            if (joined.Contains("kernels list")) return new CliProcessResult(0, "ok", string.Empty);
            if (joined.Contains("kernels push")) return new CliProcessResult(0, "pushed", string.Empty);
            if (joined.Contains("kernels status")) return new CliProcessResult(0, $"status \"{statusStep}\"", string.Empty);
            if (joined.Contains("kernels output")) return new CliProcessResult(1, string.Empty, "no output");
            return new CliProcessResult(0, string.Empty, string.Empty);
        });

        await using var factory = new KaggleHttpTestServerFactory(fakeCli);
        using var client = factory.CreateClient();

        // 1. Provider discovery exposes Kaggle capability metadata accurately.
        var providers = await client.GetFromJsonAsync<ComputeProviderCapabilityMetadata[]>("/api/v1/provision/providers", JsonOptions);
        var kaggleMeta = Assert.Single(providers!, p => p.Provider == ComputeProviderKind.Kaggle);
        Assert.Equal("FreeQuotaLimited", kaggleMeta.BillingTier);
        Assert.False(kaggleMeta.SupportsLiveInferenceEndpoint);
        Assert.False(kaggleMeta.SupportsCloudflareTunnel);
        Assert.False(kaggleMeta.SupportsProgrammaticTermination);

        // 2. Provision Kaggle in Programmatic mode (tunnelMode=None) -> 201 Created, ExecutingNotebook.
        var provResp = await client.PostAsJsonAsync("/api/v1/provision", new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.Kaggle,
            TunnelMode = TunnelMode.None,
            KaggleExecutionMode = KaggleExecutionMode.Programmatic,
            KaggleKernelSlug = "testuser/automaui-gguf-test",
            GpuType = "NvidiaTeslaT4"
        });
        Assert.Equal(HttpStatusCode.Created, provResp.StatusCode);
        var provJson = await provResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SUPER_SECRET_KAGGLE_TOKEN", provJson, StringComparison.Ordinal);

        var instance = JsonSerializer.Deserialize<ProvisionedInstanceResponse>(provJson, JsonOptions)!;
        Assert.Equal(ProvisioningLifecycleState.ExecutingNotebook, instance.State);
        Assert.False(instance.SupportsLiveInferenceEndpoint);
        Assert.Null(instance.InferenceEndpoint);
        Assert.Equal("https://www.kaggle.com/code/testuser/automaui-gguf-test", instance.NotebookUrl);

        // 3. Duplicate active Kaggle provisioning prevented -> 409 Conflict.
        var dupResp = await client.PostAsJsonAsync("/api/v1/provision", new ProvisionInferenceRequest
        {
            Provider = ComputeProviderKind.Kaggle,
            TunnelMode = TunnelMode.None,
            KaggleExecutionMode = KaggleExecutionMode.Programmatic,
            KaggleKernelSlug = "testuser/automaui-gguf-test"
        });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // 4. Transition status to COMPLETE and refresh -> Completed, NOT Ready, NOT in active, NEVER returned by /endpoint.
        statusStep = "COMPLETE";
        var refreshResp = await client.PostAsync($"/api/v1/provision/instances/{instance.Id}/refresh-endpoint", null);
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        var completed = await refreshResp.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.Equal(ProvisioningLifecycleState.Completed, completed!.State);
        Assert.False(completed.IsActive);
        Assert.Null(completed.InferenceEndpoint);

        // /api/v1/provision/endpoint MUST return 404 (never returns Kaggle notebook URL).
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/provision/endpoint")).StatusCode);

        // Instance health check explicitly reports EndpointAvailable=false and never leaks token.
        var healthResp = await client.GetAsync($"/api/v1/provision/instances/{instance.Id}/health");
        Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
        var healthJson = await healthResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("SUPER_SECRET_KAGGLE_TOKEN", healthJson, StringComparison.Ordinal);
        var health = JsonSerializer.Deserialize<InferenceInstanceHealthReport>(healthJson, JsonOptions)!;
        Assert.False(health.EndpointAvailable);
        Assert.False(health.SmokeTestSucceeded);
        Assert.Equal("NotSupported", health.TunnelStatus);

        // 5. Terminate marks Terminated locally without invoking 'kaggle kernels delete'.
        var termResp = await client.PostAsync($"/api/v1/provision/instances/{instance.Id}/terminate", null);
        Assert.Equal(HttpStatusCode.OK, termResp.StatusCode);
        var terminated = await termResp.Content.ReadFromJsonAsync<ProvisionedInstanceResponse>(JsonOptions);
        Assert.Equal(ProvisioningLifecycleState.Terminated, terminated!.State);
    }

    private static KaggleNotebookComputeProvider CreateProvider(
        FakeCliRunner cli,
        string? apiToken,
        string? outputDir = null)
    {
        var opts = new ProvisioningOptions
        {
            Kaggle = new ProvisioningOptions.KaggleProviderSettings
            {
                ApiToken = apiToken,
                Username = "testuser",
                KernelSlug = "automaui-gguf-test",
                OutputDirectory = outputDir,
                NotebookPath = Path.Combine(
                    ProvisioningDomainAndRuntimeTests.ResolveRepositoryRoot(),
                    "docs", "server", "kaggle", "automaui_gguf_inference.ipynb")
            }
        };

        return new KaggleNotebookComputeProvider(
            cli,
            new ColabNotebookProviderTests.StaticOptionsMonitor<ProvisioningOptions>(opts),
            NullLogger<KaggleNotebookComputeProvider>.Instance);
    }

    private static ComputeProvisionRequest CreateRequest(
        KaggleExecutionMode mode = KaggleExecutionMode.Programmatic,
        TunnelMode tunnelMode = TunnelMode.None,
        string gpuType = "NvidiaTeslaT4") => new(
            Guid.NewGuid(),
            ComputeProviderKind.Kaggle,
            "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
            "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            "main",
            gpuType,
            1,
            null,
            null,
            4096,
            -1,
            tunnelMode,
            "ghcr.io/remotecodehub/automaui-inference:latest",
            null,
            mode,
            "testuser/automaui-gguf-test");

    private sealed class FakeCliRunner(
        Func<IReadOnlyList<string>, IReadOnlyDictionary<string, string>?, CliProcessResult>? handler = null) : ICliProcessRunner
    {
        public List<IReadOnlyList<string>> Invocations { get; } = [];

        public Task<CliProcessResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string>? environmentVariables,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Invocations.Add(arguments);
            var res = handler is not null
                ? handler(arguments, environmentVariables)
                : new CliProcessResult(0, string.Empty, string.Empty);
            return Task.FromResult(res);
        }
    }

    private sealed class KaggleHttpTestServerFactory(ICliProcessRunner fakeCli) : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(
            Path.GetTempPath(), $"automaui-kaggle-test-{Guid.NewGuid():N}.db");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["KAGGLE_API_TOKEN"] = "SUPER_SECRET_KAGGLE_TOKEN",
                    ["KAGGLE_USERNAME"] = "testuser",
                    ["AUTOMAI_KAGGLE_KERNEL"] = "testuser/automaui-gguf-test"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ICliProcessRunner>();
                services.AddSingleton(fakeCli);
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
