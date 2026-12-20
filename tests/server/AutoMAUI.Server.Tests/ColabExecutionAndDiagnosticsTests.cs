using System.Text;
using System.Text.Json;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Provisioning;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Comprehensive tests validating the fixed Google Colab notebook structure, cell idempotency,
/// remote <c>--env</c> forwarding, manual shutdown exclusion, granular cell-failure diagnostics,
/// and strict secret redaction.
/// </summary>
public sealed class ColabExecutionAndDiagnosticsTests
{
    private static readonly string ValidAdcBase64 = Convert.ToBase64String(
        Encoding.UTF8.GetBytes("""{"type":"authorized_user","client_id":"cid.apps.googleusercontent.com","client_secret":"csec","refresh_token":"1//test-refresh-token-value"}"""));

    /// <summary>
    /// Verifies that successful Colab notebook execution forwards secrets/model config via <c>--env</c>,
    /// strips <c>automaui-colab-shutdown</c> from the executed copy, and extracts the Quick Tunnel URL.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_Success_ForwardsEnvStripsShutdownCellAndExtractsEndpoint()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        Assert.True(File.Exists(notebookPath), $"Expected notebook at {notebookPath}");

        IReadOnlyList<string>? capturedExecArgs = null;
        string? executedNotebookContent = null;

        var runner = new DelegateCliRunner((exe, args, env, _, _) =>
        {
            if (args.Contains("exec"))
            {
                capturedExecArgs = args;
                var fileIdx = args.ToList().IndexOf("--file");
                Assert.True(fileIdx >= 0 && fileIdx + 1 < args.Count);
                executedNotebookContent = File.ReadAllText(args[fileIdx + 1], Encoding.UTF8);
                return Task.FromResult(new CliProcessResult(
                    0,
                    "[CELL:automaui-colab-tunnel] Endpoint: https://test-colab-ready.trycloudflare.com\n[CELL:automaui-colab-verify] Public HTTPS readiness check passed.",
                    string.Empty,
                    TimedOut: false));
            }

            return Task.FromResult(new CliProcessResult(0, "ok", string.Empty, TimedOut: false));
        });

        var options = CreateOptions(notebookPath);
        var provider = new ColabNotebookComputeProvider(runner, options, NullLogger<ColabNotebookComputeProvider>.Instance);

        var result = await provider.ProvisionAsync(new ComputeProvisionRequest(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
            "qwen2.5-1.5b-instruct-q4_k_m.gguf", null, "T4", 1, 16, null, 4096, -1,
            TunnelMode.CloudflareQuickTunnel, "ghcr.io/remotecodehub/automaui:latest", "automaui-test"));

        Assert.True(result.IsSuccess);
        Assert.Equal("https://test-colab-ready.trycloudflare.com", result.InferenceEndpoint);
        Assert.Equal(ProvisioningLifecycleState.EstablishingTunnel, result.ResultingState);
        Assert.NotNull(capturedExecArgs);
        Assert.Contains("HF_TOKEN=hf_test_secret_token_12345", capturedExecArgs!);
        Assert.Contains("AUTOMAI_COLAB_API_KEY=colab_api_secret_98765", capturedExecArgs!);
        Assert.Contains("HF_REPO_ID=Qwen/Qwen2.5-1.5B-Instruct-GGUF", capturedExecArgs!);
        Assert.NotNull(executedNotebookContent);
        Assert.DoesNotContain("automaui-colab-shutdown", executedNotebookContent!, StringComparison.Ordinal);
        Assert.Contains("automaui-colab-verify", executedNotebookContent!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that cell failures are classified into specific stable error codes with failing cell ID
    /// and non-secret diagnostics preserved while secrets are strictly redacted.
    /// </summary>
    [Theory]
    [InlineData("[CELL:automaui-colab-install]\nModuleNotFoundError: No module named 'requests'", "COLAB_DEPENDENCY_MISSING", "automaui-colab-install")]
    [InlineData("[CELL:automaui-colab-model]\nRepositoryNotFoundError: 404 Client Error", "COLAB_MODEL_DOWNLOAD_FAILED", "automaui-colab-model")]
    [InlineData("[CELL:automaui-colab-start-server]\nRuntimeError: llama-server exited early (code 137)", "COLAB_SERVER_STARTUP_FAILED", "automaui-colab-start-server")]
    [InlineData("[CELL:automaui-colab-tunnel]\nTimeoutError: Timed out waiting for temporary HTTPS tunnel URL", "COLAB_TUNNEL_FAILED", "automaui-colab-tunnel")]
    [InlineData("[CELL:automaui-colab-verify]\nRuntimeError: Public inference endpoint failed after 18 attempts: NameResolutionError", "COLAB_DNS_OR_READINESS_FAILED", "automaui-colab-verify")]
    public async Task ProvisionAsync_CellFailure_ClassifiesErrorCodePreservesCellAndRedactsSecrets(
        string simulatedStderr,
        string expectedErrorCode,
        string expectedCellId)
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        const string hfSecret = "hf_test_secret_token_12345";
        const string apiSecret = "colab_api_secret_98765";

        var runner = new DelegateCliRunner((_, args, _, _, _) =>
        {
            if (args.Contains("exec"))
            {
                // Intentionally embed secrets into simulated CLI output to prove strict redaction.
                var leakedOutput = $"{simulatedStderr}\nAuthorization: Bearer {apiSecret}\nHF={hfSecret}";
                return Task.FromResult(new CliProcessResult(1, string.Empty, leakedOutput, TimedOut: false));
            }

            return Task.FromResult(new CliProcessResult(0, "ok", string.Empty, TimedOut: false));
        });

        var provider = new ColabNotebookComputeProvider(runner, CreateOptions(notebookPath, hfSecret, apiSecret), NullLogger<ColabNotebookComputeProvider>.Instance);
        var result = await provider.ProvisionAsync(new ComputeProvisionRequest(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, "Qwen/Test", "model.gguf", null,
            "T4", 1, 16, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "img", "s1"));

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.Equal($"Failed:{expectedCellId}", result.NotebookExecutionStatus);
        Assert.Contains(expectedCellId, result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.NotNull(result.OutputArtifactsSummary);
        Assert.DoesNotContain(hfSecret, result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.DoesNotContain(apiSecret, result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.DoesNotContain(hfSecret, result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.DoesNotContain(apiSecret, result.OutputArtifactsSummary!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the canonical Colab notebook guarantees clean re-execution without residual state,
    /// installs dependencies before importing them, prefers fresh PUBLIC_URL, and retries transient tunnel statuses.
    /// </summary>
    [Fact]
    public void CanonicalColabNotebook_SupportsCleanReExecutionAndReadinessRetries()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        Assert.True(ColabNotebookComputeProvider.TryValidateNotebook(notebookPath, out var err), err);

        using var doc = JsonDocument.Parse(File.ReadAllText(notebookPath, Encoding.UTF8));
        var cells = doc.RootElement.GetProperty("cells").EnumerateArray().ToList();

        string GetCellSource(string id)
        {
            var cell = cells.Single(c => c.TryGetProperty("id", out var p) && p.GetString() == id);
            return string.Concat(cell.GetProperty("source").EnumerateArray().Select(static l => l.GetString()));
        }

        var installSrc = GetCellSource("automaui-colab-install");
        Assert.True(installSrc.IndexOf("pip\", \"install", StringComparison.Ordinal) < installSrc.IndexOf("import requests", StringComparison.Ordinal));
        Assert.Contains("pkill", installSrc, StringComparison.Ordinal);

        var startSrc = GetCellSource("automaui-colab-start-server");
        Assert.Contains("pkill", startSrc, StringComparison.Ordinal);

        var tunnelSrc = GetCellSource("automaui-colab-tunnel");
        Assert.Contains("import pathlib", tunnelSrc, StringComparison.Ordinal);
        Assert.Contains("pkill", tunnelSrc, StringComparison.Ordinal);

        var verifySrc = GetCellSource("automaui-colab-verify");
        Assert.True(verifySrc.IndexOf("globals().get(\"PUBLIC_URL\")", StringComparison.Ordinal) < verifySrc.IndexOf("AUTOMAI_COLAB_ENDPOINT", StringComparison.Ordinal));
        Assert.Contains("retryable_statuses", verifySrc, StringComparison.Ordinal);
        Assert.Contains("530", verifySrc, StringComparison.Ordinal);
    }

    private static IOptionsMonitor<ProvisioningOptions> CreateOptions(
        string notebookPath,
        string hfToken = "hf_test_secret_token_12345",
        string apiKey = "colab_api_secret_98765")
    {
        var opts = new ProvisioningOptions
        {
            HuggingFaceToken = hfToken,
            InferenceApiKey = apiKey,
            Colab = new ProvisioningOptions.ColabProviderSettings
            {
                NotebookPath = notebookPath,
                AuthBase64 = ValidAdcBase64,
                ApiKey = apiKey,
                ExecutionTimeoutSeconds = 120
            }
        };

        return new StaticOptionsMonitor<ProvisioningOptions>(opts);
    }

    private sealed class DelegateCliRunner(
        Func<string, IReadOnlyList<string>, IReadOnlyDictionary<string, string>?, TimeSpan, CancellationToken, Task<CliProcessResult>> handler) : ICliProcessRunner
    {
        public Task<CliProcessResult> RunAsync(
            string executable,
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string>? environmentVariables,
            TimeSpan timeout,
            CancellationToken cancellationToken = default) =>
            handler(executable, arguments, environmentVariables, timeout, cancellationToken);
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
