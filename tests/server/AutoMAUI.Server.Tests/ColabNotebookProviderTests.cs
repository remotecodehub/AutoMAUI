using System.Text;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Provisioning;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic unit tests for <see cref="ColabNotebookComputeProvider"/> using a fake <see cref="ICliProcessRunner"/>.
/// Covers ADC authentication, missing secrets, notebook cell validation, quota exhaustion, unsupported CLI options,
/// execution timeouts, Quick Tunnel endpoint discovery, status checks, and termination without live Colab access.
/// </summary>
public sealed class ColabNotebookProviderTests
{
    /// <summary>
    /// Valid base64-encoded Google ADC JSON fixture for offline tests.
    /// </summary>
    private static readonly string ValidAdcB64 = Convert.ToBase64String(
        Encoding.UTF8.GetBytes("""{"client_id":"test-client","refresh_token":"test-refresh","type":"authorized_user"}"""));

    /// <summary>
    /// Verifies that the real repository notebook passes structural validation for all 6 required cell IDs.
    /// </summary>
    [Fact]
    public void RepositoryColabNotebook_ContainsAllRequiredCellIds()
    {
        var notebookPath = Path.Combine(
            ProvisioningDomainAndRuntimeTests.ResolveRepositoryRoot(),
            "docs", "server", "colab", "automaui_gguf_inference.ipynb");

        Assert.True(ColabNotebookComputeProvider.TryValidateNotebook(notebookPath, out var error), error);
    }

    /// <summary>
    /// Verifies provisioning fails early with <c>COLAB_SECRETS_MISSING</c> when HF_TOKEN or API key is absent.
    /// </summary>
    [Fact]
    public async Task ColabProvider_MissingSecrets_FailsBeforeCliExecution()
    {
        var cli = new FakeCliRunner();
        var provider = CreateProvider(cli, hfToken: null, apiKey: null, authB64: ValidAdcB64);

        var result = await provider.ProvisionAsync(CreateRequest());

        Assert.False(result.IsSuccess);
        Assert.Equal("COLAB_SECRETS_MISSING", result.ErrorCode);
        Assert.Empty(cli.Invocations);
    }

    /// <summary>
    /// Verifies invalid base64 ADC credentials fail with <c>COLAB_AUTH_INVALID</c> without invoking CLI.
    /// </summary>
    [Fact]
    public async Task ColabProvider_InvalidAdcBase64_FailsSafely()
    {
        var cli = new FakeCliRunner();
        var provider = CreateProvider(cli, hfToken: "hf_dummy", apiKey: "api_dummy", authB64: "not-valid-base64!!!");

        var result = await provider.ProvisionAsync(CreateRequest());

        Assert.False(result.IsSuccess);
        Assert.Equal("COLAB_AUTH_INVALID", result.ErrorCode);
        Assert.Empty(cli.Invocations);
    }

    /// <summary>
    /// Verifies successful Colab notebook provisioning injects secrets via environment variables (not CLI arguments)
    /// and extracts the dynamically generated Cloudflare Quick Tunnel URL.
    /// </summary>
    [Fact]
    public async Task ColabProvider_SuccessfulProvisioning_ExtractsQuickTunnelAndInjectsSecretsViaEnv()
    {
        var cli = new FakeCliRunner((args, env) =>
        {
            var joined = string.Join(' ', args);
            if (joined.Contains("sessions")) return new CliProcessResult(0, "ok", string.Empty);
            if (joined.Contains("status")) return new CliProcessResult(1, string.Empty, "not found");
            if (joined.Contains("new")) return new CliProcessResult(0, "allocated T4", string.Empty);
            if (joined.Contains("exec"))
            {
                // Verify secrets are passed via environment variables, never in CLI arguments.
                Assert.DoesNotContain(args, a => a.Contains("hf_secret_test", StringComparison.Ordinal));
                Assert.DoesNotContain(args, a => a.Contains("colab_key_secret", StringComparison.Ordinal));
                Assert.Equal("hf_secret_test", env!["HF_TOKEN"]);
                Assert.Equal("colab_key_secret", env["AUTOMAI_COLAB_API_KEY"]);
                return new CliProcessResult(0, "Tunnel ready: https://colab-node-99.trycloudflare.com\n", string.Empty);
            }

            return new CliProcessResult(0, string.Empty, string.Empty);
        });

        var provider = CreateProvider(cli, hfToken: "hf_secret_test", apiKey: "colab_key_secret", authB64: ValidAdcB64);
        var result = await provider.ProvisionAsync(CreateRequest());

        Assert.True(result.IsSuccess);
        Assert.Equal("https://colab-node-99.trycloudflare.com", result.InferenceEndpoint);
        Assert.Equal("automaui-inference", result.ProviderResourceId);
        Assert.Equal("Completed", result.NotebookExecutionStatus);
    }

    /// <summary>
    /// Verifies Colab GPU quota exhaustion, unsupported CLI options, and execution timeouts map to specific error codes.
    /// </summary>
    [Theory]
    [InlineData("new", "Cannot connect to GPU backend: usage limit / quota reached", false, "COLAB_GPU_QUOTA_EXHAUSTED")]
    [InlineData("exec", "error: unrecognized arguments: --unsupported-flag", false, "COLAB_UNSUPPORTED_CLI_OPTION")]
    [InlineData("exec", "timed out", true, "COLAB_EXECUTION_TIMEOUT")]
    public async Task ColabProvider_ClassifiesQuotaUnsupportedOptionAndTimeoutFailures(
        string failingStep,
        string stderr,
        bool timedOut,
        string expectedCode)
    {
        var cli = new FakeCliRunner((args, _) =>
        {
            var joined = string.Join(' ', args);
            if (joined.Contains("sessions")) return new CliProcessResult(0, "ok", string.Empty);
            if (joined.Contains("status")) return new CliProcessResult(1, string.Empty, "missing");
            if (joined.Contains(failingStep)) return new CliProcessResult(1, string.Empty, stderr, timedOut);
            return new CliProcessResult(0, "ok", string.Empty);
        });

        var provider = CreateProvider(cli, hfToken: "hf_dummy", apiKey: "api_dummy", authB64: ValidAdcB64);
        var result = await provider.ProvisionAsync(CreateRequest());

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.ErrorCode);
    }

    /// <summary>
    /// Verifies <see cref="ColabNotebookComputeProvider.GetStatusAsync"/> checks status without triggering provisioning,
    /// detects disconnected runtimes, and <see cref="ColabNotebookComputeProvider.TerminateAsync"/> calls <c>stop</c>.
    /// </summary>
    [Fact]
    public async Task ColabProvider_StatusAndTermination_DoNotReprovisionAndReportDisconnection()
    {
        var cli = new FakeCliRunner((args, _) =>
        {
            var joined = string.Join(' ', args);
            if (joined.Contains("status")) return new CliProcessResult(1, string.Empty, "session not found");
            if (joined.Contains("stop")) return new CliProcessResult(0, "stopped", string.Empty);
            return new CliProcessResult(0, string.Empty, string.Empty);
        });

        var provider = CreateProvider(cli, hfToken: "hf_dummy", apiKey: "api_dummy", authB64: ValidAdcB64);
        var op = ProvisioningOperation.Create(
            ComputeProviderKind.GoogleColab, "Qwen/Qwen2.5-1.5B-Instruct-GGUF", "qwen2.5-1.5b-instruct-q4_k_m.gguf",
            "main", "T4", 1, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "automaui-inference", DateTimeOffset.UtcNow);

        var status = await provider.GetStatusAsync(op);
        Assert.False(status.IsReachable);
        Assert.Equal("Disconnected", status.NotebookExecutionStatus);
        Assert.DoesNotContain(cli.Invocations, args => args.Contains("exec") || args.Contains("new"));

        var terminated = await provider.TerminateAsync(op);
        Assert.True(terminated);
        Assert.Contains(cli.Invocations, args => args.Contains("stop"));
    }

    private static ColabNotebookComputeProvider CreateProvider(
        FakeCliRunner cli,
        string? hfToken,
        string? apiKey,
        string? authB64)
    {
        var opts = new ProvisioningOptions
        {
            HuggingFaceToken = hfToken,
            Colab = new ProvisioningOptions.ColabProviderSettings
            {
                AuthBase64 = authB64,
                ApiKey = apiKey,
                NotebookPath = Path.Combine(
                    ProvisioningDomainAndRuntimeTests.ResolveRepositoryRoot(),
                    "docs", "server", "colab", "automaui_gguf_inference.ipynb")
            }
        };

        return new ColabNotebookComputeProvider(
            cli,
            new StaticOptionsMonitor<ProvisioningOptions>(opts),
            NullLogger<ColabNotebookComputeProvider>.Instance);
    }

    private static ComputeProvisionRequest CreateRequest() => new(
        Guid.NewGuid(),
        ComputeProviderKind.GoogleColab,
        "Qwen/Qwen2.5-1.5B-Instruct-GGUF",
        "qwen2.5-1.5b-instruct-q4_k_m.gguf",
        "main",
        "T4",
        1,
        null,
        null,
        4096,
        -1,
        TunnelMode.CloudflareQuickTunnel,
        "ghcr.io/remotecodehub/automaui-inference:latest",
        "automaui-inference");

    /// <summary>
    /// Deterministic fake <see cref="ICliProcessRunner"/> recording all invocations.
    /// </summary>
    private sealed class FakeCliRunner(
        Func<IReadOnlyList<string>, IReadOnlyDictionary<string, string>?, CliProcessResult>? handler = null) : ICliProcessRunner
    {
        /// <summary>
        /// Gets the recorded argument lists invoked during the test.
        /// </summary>
        public List<IReadOnlyList<string>> Invocations { get; } = [];

        /// <summary>
        /// Simulates running a CLI command.
        /// </summary>
        public Task<CliProcessResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string>? environmentVariables,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            Invocations.Add(arguments);
            var res = handler is not null
                ? handler(arguments, environmentVariables)
                : new CliProcessResult(0, string.Empty, string.Empty);
            return Task.FromResult(res);
        }
    }

    /// <summary>
    /// Simple <see cref="IOptionsMonitor{T}"/> wrapper for unit tests.
    /// </summary>
    internal sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        /// <summary>
        /// Gets the configured value.
        /// </summary>
        public T CurrentValue => value;

        /// <summary>
        /// Returns the configured value.
        /// </summary>
        public T Get(string? name) => value;

        /// <summary>
        /// No-op change listener.
        /// </summary>
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
