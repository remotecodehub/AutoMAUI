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
/// Deterministic unit tests for <see cref="ColabNotebookValidator"/> and the hardened
/// <see cref="ColabNotebookComputeProvider"/> execution contract (BOM prevention, SHA-256 verification,
/// nbformat schema checks, <c>colab version</c> probing, <c>_output.ipynb</c> diagnostics, and cleanup).
/// </summary>
public sealed class ColabNotebookValidatorTests
{
    private static readonly string ValidAdcBase64 = Convert.ToBase64String(
        Encoding.UTF8.GetBytes("""{"type":"authorized_user","client_id":"cid.apps.googleusercontent.com","client_secret":"csec","refresh_token":"1//test-refresh-token-value"}"""));

    /// <summary>
    /// Verifies that the canonical repository notebook is valid UTF-8 without BOM, nbformat 4.x,
    /// has unique cell IDs, and defines all required non-empty AutoMAUI code cells.
    /// </summary>
    [Fact]
    public void CanonicalRepositoryNotebook_PassesStrictValidationWithoutBom()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        var result = ColabNotebookValidator.ValidateFile(notebookPath, ColabNotebookComputeProvider.RequiredCellIds, rejectUtf8Bom: true);

        Assert.True(result.IsValid, result.ErrorMessage);
        Assert.False(result.HasUtf8Bom);
        Assert.Equal(4, result.NbFormat);
        Assert.NotNull(result.Sha256);
        Assert.Equal(64, result.Sha256!.Length);
        Assert.True(result.ByteLength > 1000);
        Assert.True(result.CodeCellCount >= ColabNotebookComputeProvider.RequiredCellIds.Length);
        foreach (var requiredId in ColabNotebookComputeProvider.RequiredCellIds)
        {
            Assert.Contains(requiredId, result.CodeCellIds);
        }
    }

    /// <summary>
    /// Verifies that a UTF-8 BOM prefix is explicitly detected and rejected, preventing
    /// <c>google-colab-cli</c> / <c>nbformat.reader.NotJSONError</c>.
    /// </summary>
    [Fact]
    public void ValidateBytes_WithUtf8Bom_FailsWithBomDetectedError()
    {
        var validJson = BuildMinimalValidNotebookJson();
        var bomBytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(validJson)).ToArray();

        var result = ColabNotebookValidator.ValidateBytes(
            bomBytes,
            "bom-notebook.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds,
            rejectUtf8Bom: true);

        Assert.False(result.IsValid);
        Assert.True(result.HasUtf8Bom);
        Assert.Equal("COLAB_NOTEBOOK_BOM_DETECTED", result.ErrorCode);
        Assert.NotNull(result.Sha256);
    }

    /// <summary>
    /// Verifies that malformed JSON (e.g., SQL logs or truncated text) fails deterministically
    /// before any Colab runtime is allocated.
    /// </summary>
    [Fact]
    public void ValidateBytes_MalformedJson_FailsWithInvalidJson()
    {
        var bytes = Encoding.UTF8.GetBytes("SELECT * FROM ProvisionedInferenceInstances;");
        var result = ColabNotebookValidator.ValidateBytes(
            bytes,
            "corrupted.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);

        Assert.False(result.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_INVALID_JSON", result.ErrorCode);
    }

    /// <summary>
    /// Verifies that missing or invalid nbformat metadata is rejected.
    /// </summary>
    [Fact]
    public void ValidateBytes_InvalidMetadataOrNbformat_FailsWithInvalidSchema()
    {
        var invalidNbformat = """{"nbformat":3,"nbformat_minor":0,"metadata":{},"cells":[]}""";
        var r1 = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(invalidNbformat),
            "v3.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);
        Assert.False(r1.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_INVALID_SCHEMA", r1.ErrorCode);

        var missingMetadata = """{"nbformat":4,"nbformat_minor":5,"cells":[]}""";
        var r2 = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(missingMetadata),
            "no-meta.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);
        Assert.False(r2.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_INVALID_SCHEMA", r2.ErrorCode);
    }

    /// <summary>
    /// Verifies that duplicate cell IDs are rejected.
    /// </summary>
    [Fact]
    public void ValidateBytes_DuplicateCellIds_FailsWithDuplicateCellId()
    {
        var json = """
        {
          "nbformat": 4,
          "nbformat_minor": 5,
          "metadata": {},
          "cells": [
            { "cell_type": "code", "id": "automaui-colab-config", "source": ["print(1)"], "metadata": {}, "outputs": [], "execution_count": null },
            { "cell_type": "code", "id": "automaui-colab-config", "source": ["print(2)"], "metadata": {}, "outputs": [], "execution_count": null }
          ]
        }
        """;

        var result = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(json),
            "dup.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);

        Assert.False(result.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_DUPLICATE_CELL_ID", result.ErrorCode);
    }

    /// <summary>
    /// Verifies that invalid cell <c>source</c> types (non-string, non-string-array) are rejected.
    /// </summary>
    [Fact]
    public void ValidateBytes_InvalidCellSource_FailsWithInvalidSchema()
    {
        var json = """
        {
          "nbformat": 4,
          "nbformat_minor": 5,
          "metadata": {},
          "cells": [
            { "cell_type": "code", "id": "automaui-colab-config", "source": [123], "metadata": {}, "outputs": [], "execution_count": null }
          ]
        }
        """;

        var result = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(json),
            "bad-source.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);

        Assert.False(result.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_INVALID_SCHEMA", result.ErrorCode);
    }

    /// <summary>
    /// Verifies that missing required cells and empty required code cells are rejected.
    /// </summary>
    [Fact]
    public void ValidateBytes_MissingOrEmptyRequiredCells_FailsDeterministically()
    {
        var missingJson = """
        {
          "nbformat": 4,
          "nbformat_minor": 5,
          "metadata": {},
          "cells": [
            { "cell_type": "code", "id": "automaui-colab-config", "source": ["print(1)"], "metadata": {}, "outputs": [], "execution_count": null }
          ]
        }
        """;

        var rMissing = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(missingJson),
            "missing.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);
        Assert.False(rMissing.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_MISSING_CELLS", rMissing.ErrorCode);

        var emptyCellJson = BuildMinimalValidNotebookJson(emptyCellId: "automaui-colab-verify");
        var rEmpty = ColabNotebookValidator.ValidateBytes(
            Encoding.UTF8.GetBytes(emptyCellJson),
            "empty-cell.ipynb",
            ColabNotebookComputeProvider.RequiredCellIds);
        Assert.False(rEmpty.IsValid);
        Assert.Equal("COLAB_NOTEBOOK_EMPTY_REQUIRED_CELL", rEmpty.ErrorCode);
    }

    /// <summary>
    /// Verifies that <see cref="ColabNotebookValidator.CreateExecutionArtifact"/> writes strict UTF-8
    /// WITHOUT BOM (first byte is <c>'{'</c> / <c>0x7B</c>), excludes <c>automaui-colab-shutdown</c>,
    /// computes matching SHA-256, and leaves the source file untouched.
    /// </summary>
    [Fact]
    public void CreateExecutionArtifact_WritesBomFreeUtf8AndMatchesSha256()
    {
        var sourcePath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        var sourceShaBefore = ColabNotebookValidator.ComputeSha256Hex(File.ReadAllBytes(sourcePath));

        var artifact = ColabNotebookValidator.CreateExecutionArtifact(
            sourcePath,
            "automaui-colab-shutdown",
            ColabNotebookComputeProvider.RequiredCellIds);

        try
        {
            Assert.True(File.Exists(artifact.ExecutionNotebookPath));
            var writtenBytes = File.ReadAllBytes(artifact.ExecutionNotebookPath);

            // Critical regression test for NotJSONError: first byte MUST be '{' (0x7B), NEVER 0xEF BOM!
            Assert.True(writtenBytes.Length > 0);
            Assert.Equal((byte)'{', writtenBytes[0]);
            Assert.False(writtenBytes.Length >= 3 && writtenBytes[0] == 0xEF && writtenBytes[1] == 0xBB && writtenBytes[2] == 0xBF);

            Assert.Equal(artifact.ExecutionByteLength, writtenBytes.LongLength);
            Assert.Equal(artifact.ExecutionSha256, ColabNotebookValidator.ComputeSha256Hex(writtenBytes));
            Assert.Equal(sourceShaBefore, artifact.SourceSha256);
            Assert.Equal(sourceShaBefore, ColabNotebookValidator.ComputeSha256Hex(File.ReadAllBytes(sourcePath)));
            Assert.EndsWith("_output.ipynb", artifact.ExpectedOutputNotebookPath, StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(artifact.ExecutionNotebookPath))
            {
                File.Delete(artifact.ExecutionNotebookPath);
            }
        }
    }

    /// <summary>
    /// Verifies that <see cref="ColabNotebookComputeProvider.ProvisionAsync"/> records CLI version,
    /// notebook SHA-256, parses <c>_output.ipynb</c> cell error diagnostics, cleans up both temporary
    /// notebook files and the temporary ADC file, and redacts all secrets.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_OutputNotebookError_ExtractsCellIndexExceptionAndCleansUpArtifacts()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        const string hfSecret = "hf_super_secret_token_999";
        const string apiSecret = "api_super_secret_key_888";

        string? capturedExecFilePath = null;
        string? capturedOutputFilePath = null;
        string? capturedAdcPath = null;
        byte[]? capturedExecBytes = null;

        var runner = new DelegateCliRunner((_, args, env, _, _) =>
        {
            if (env is not null && env.TryGetValue("GOOGLE_APPLICATION_CREDENTIALS", out var adc))
            {
                capturedAdcPath = adc;
            }

            if (args.Count == 1 && args[0] == "version")
            {
                return Task.FromResult(new CliProcessResult(0, "Version: 0.8.1\n", string.Empty, TimedOut: false));
            }

            if (args.Contains("exec"))
            {
                var idx = args.ToList().IndexOf("--file");
                capturedExecFilePath = args[idx + 1];
                capturedExecBytes = File.ReadAllBytes(capturedExecFilePath);

                // Simulate google-colab-cli writing <stem>_output.ipynb with a failing cell error.
                var stem = Path.GetFileNameWithoutExtension(capturedExecFilePath);
                capturedOutputFilePath = Path.Combine(Path.GetDirectoryName(capturedExecFilePath)!, $"{stem}_output.ipynb");
                var outputJson = $$"""
                {
                  "nbformat": 4,
                  "nbformat_minor": 5,
                  "metadata": {},
                  "cells": [
                    {
                      "cell_type": "code",
                      "id": "automaui-colab-config",
                      "execution_count": 1,
                      "source": ["print('ok')"],
                      "metadata": {},
                      "outputs": [{ "output_type": "stream", "name": "stdout", "text": ["[CELL:automaui-colab-config] ok\n"] }]
                    },
                    {
                      "cell_type": "code",
                      "id": "automaui-colab-start-server",
                      "execution_count": 2,
                      "source": ["raise RuntimeError('boom')"],
                      "metadata": {},
                      "outputs": [
                        {
                          "output_type": "error",
                          "ename": "RuntimeError",
                          "evalue": "AUTOMAUI_ERR=COLAB_SERVER_STARTUP_FAILED llama-server exited early Bearer {{apiSecret}} {{hfSecret}}",
                          "traceback": ["Traceback (most recent call last):\n", "RuntimeError: llama-server exited early\n"]
                        }
                      ]
                    }
                  ]
                }
                """;
                File.WriteAllBytes(capturedOutputFilePath, ColabNotebookValidator.Utf8NoBom.GetBytes(outputJson));

                return Task.FromResult(new CliProcessResult(1, "Executing cell 2...", "Cell execution failed", TimedOut: false));
            }

            return Task.FromResult(new CliProcessResult(0, "ok", string.Empty, TimedOut: false));
        });

        var provider = new ColabNotebookComputeProvider(runner, CreateOptions(notebookPath, hfSecret, apiSecret), NullLogger<ColabNotebookComputeProvider>.Instance);
        var result = await provider.ProvisionAsync(new ComputeProvisionRequest(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, "Qwen/Test", "model.gguf", null,
            "T4", 1, 16, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "img", "s1"));

        Assert.False(result.IsSuccess);
        Assert.Equal("COLAB_SERVER_STARTUP_FAILED", result.ErrorCode);
        Assert.Equal("Failed:automaui-colab-start-server", result.NotebookExecutionStatus);
        Assert.Contains("automaui-colab-start-server", result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.Contains("RuntimeError", result.SafeErrorMessage!, StringComparison.Ordinal);

        // Diagnostics contain CLI version, scope, exit code, and SHA-256, with zero secret leakage.
        Assert.NotNull(result.OutputArtifactsSummary);
        Assert.Contains("cli=0.8.1", result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.Contains("scope=remote", result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.Contains("exit=1", result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.Contains("sha256=", result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.DoesNotContain(hfSecret, result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.DoesNotContain(apiSecret, result.SafeErrorMessage!, StringComparison.Ordinal);
        Assert.DoesNotContain(hfSecret, result.OutputArtifactsSummary!, StringComparison.Ordinal);
        Assert.DoesNotContain(apiSecret, result.OutputArtifactsSummary!, StringComparison.Ordinal);

        // Exact bytes passed to colab exec had NO BOM.
        Assert.NotNull(capturedExecBytes);
        Assert.Equal((byte)'{', capturedExecBytes![0]);

        // All temporary files (ADC, exec notebook, and _output.ipynb) were cleaned up in finally.
        Assert.NotNull(capturedAdcPath);
        Assert.False(File.Exists(capturedAdcPath!), "Temporary ADC file must be deleted.");
        Assert.NotNull(capturedExecFilePath);
        Assert.False(File.Exists(capturedExecFilePath!), "Temporary execution notebook must be deleted.");
        Assert.NotNull(capturedOutputFilePath);
        Assert.False(File.Exists(capturedOutputFilePath!), "Temporary _output.ipynb must be deleted.");
    }

    /// <summary>
    /// Verifies that a bound profile without a resolved secret fails closed with
    /// <c>COLAB_PROFILE_SECRET_UNAVAILABLE</c> and never falls back to global <c>AuthBase64</c>.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_ProfileBoundWithoutResolvedSecret_DoesNotFallbackToGlobalAuth()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        var cliInvoked = false;
        var runner = new DelegateCliRunner((_, _, _, _, _) =>
        {
            cliInvoked = true;
            return Task.FromResult(new CliProcessResult(0, "ok", string.Empty, TimedOut: false));
        });

        var provider = new ColabNotebookComputeProvider(runner, CreateOptions(notebookPath), NullLogger<ColabNotebookComputeProvider>.Instance);
        var result = await provider.ProvisionAsync(new ComputeProvisionRequest(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, "Qwen/Test", "model.gguf", null,
            "T4", 1, 16, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "img", "s1",
            ProviderProfileId: Guid.NewGuid(),
            ResolvedProfileSecret: null));

        Assert.False(result.IsSuccess);
        Assert.Equal("COLAB_PROFILE_SECRET_UNAVAILABLE", result.ErrorCode);
        Assert.False(cliInvoked, "CLI must never be invoked when profile secret resolution fails.");
    }

    /// <summary>
    /// Verifies that <c>AUTOMAUI_READY endpoint=... model=...</c> is extracted cleanly from verified output.
    /// </summary>
    [Fact]
    public async Task ProvisionAsync_ReadyMarker_ExtractsVerifiedEndpoint()
    {
        var notebookPath = ColabNotebookComputeProvider.ResolveNotebookPath("docs/server/colab/automaui_gguf_inference.ipynb");
        var runner = new DelegateCliRunner((_, args, _, _, _) =>
        {
            if (args.Count == 1 && args[0] == "version")
            {
                return Task.FromResult(new CliProcessResult(0, "Version: 0.8.1\n", string.Empty, TimedOut: false));
            }

            if (args.Contains("exec"))
            {
                return Task.FromResult(new CliProcessResult(
                    0,
                    "[CELL:automaui-colab-verify] AUTOMAUI_READY endpoint=https://verified-ready.trycloudflare.com model=qwen2.5-1.5b-instruct-q4_k_m.gguf\n",
                    string.Empty,
                    TimedOut: false));
            }

            return Task.FromResult(new CliProcessResult(0, "ok", string.Empty, TimedOut: false));
        });

        var provider = new ColabNotebookComputeProvider(runner, CreateOptions(notebookPath), NullLogger<ColabNotebookComputeProvider>.Instance);
        var result = await provider.ProvisionAsync(new ComputeProvisionRequest(
            Guid.NewGuid(), ComputeProviderKind.GoogleColab, "Qwen/Test", "model.gguf", null,
            "T4", 1, 16, null, 4096, -1, TunnelMode.CloudflareQuickTunnel, "img", "s1"));

        Assert.True(result.IsSuccess);
        Assert.Equal("https://verified-ready.trycloudflare.com", result.InferenceEndpoint);
        Assert.Contains("cli=0.8.1", result.OutputArtifactsSummary!, StringComparison.Ordinal);
    }

    private static string BuildMinimalValidNotebookJson(string? emptyCellId = null)
    {
        var cells = ColabNotebookComputeProvider.RequiredCellIds.Select(id => new
        {
            cell_type = "code",
            id,
            metadata = new { },
            execution_count = (int?)null,
            outputs = Array.Empty<object>(),
            source = id == emptyCellId ? new[] { "   " } : new[] { $"print('{id}')\n" }
        }).ToArray();

        return JsonSerializer.Serialize(new
        {
            nbformat = 4,
            nbformat_minor = 5,
            metadata = new { },
            cells
        });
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
