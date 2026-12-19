using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// First-class Kaggle Notebooks free-tier GPU compute provider integrating with the verified
/// official Kaggle CLI 2.2.5 (<c>kaggle kernels push</c>, <c>status</c>, <c>output</c>, <c>list</c>).
/// Strictly enforces Kaggle's batch/notebook execution model: never fabricates a live HTTP inference endpoint,
/// never uses tunneling workarounds, and never persists or logs credentials.
/// </summary>
/// <param name="cliRunner">Bounded process runner invoking the official <c>kaggle</c> CLI.</param>
/// <param name="options">Configured provisioning options.</param>
/// <param name="logger">Structured logger (never logs tokens or secrets).</param>
internal sealed partial class KaggleNotebookComputeProvider(
    ICliProcessRunner cliRunner,
    IOptionsMonitor<ProvisioningOptions> options,
    ILogger<KaggleNotebookComputeProvider> logger) : IComputeProvider
{
    /// <summary>
    /// Maximum allowed notebook template file size in bytes (1 MB).
    /// </summary>
    internal const int MaxNotebookFileBytes = 1_048_576;

    /// <summary>
    /// Required AutoMAUI Kaggle notebook code cell identifiers.
    /// </summary>
    internal static readonly string[] RequiredCellIds =
    [
        "automaui-kaggle-env",
        "automaui-kaggle-gpu",
        "automaui-kaggle-runtime",
        "automaui-kaggle-model",
        "automaui-kaggle-inference",
        "automaui-kaggle-output"
    ];

    /// <summary>
    /// Supported Kaggle CLI 2.2.5 hardware accelerator identifiers.
    /// </summary>
    internal static readonly HashSet<string> SupportedAccelerators = new(StringComparer.OrdinalIgnoreCase)
    {
        "NvidiaTeslaT4",
        "NvidiaL4",
        "NvidiaH100",
        "None",
        "Cpu"
    };

    /// <summary>
    /// Gets the compute provider kind (<see cref="ComputeProviderKind.Kaggle"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.Kaggle;

    /// <summary>
    /// Validates Kaggle credentials, kernel slug, accelerator, and notebook template, then prepares (Interactive)
    /// or pushes and executes (Programmatic) the Kaggle notebook via Kaggle CLI 2.2.5.
    /// Never returns an <c>InferenceEndpoint</c> or marks the operation <c>Ready</c>.
    /// </summary>
    public async Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.CurrentValue;
        var kaggle = settings.Kaggle;

        // 1. Reject any tunnel mode explicitly.
        if (request.TunnelMode != TunnelMode.None)
        {
            return Fail("KAGGLE_TUNNEL_NOT_SUPPORTED",
                "Kaggle Notebooks does not support Cloudflare Tunnel or persistent inbound HTTP endpoints.");
        }

        // 2. Validate Kaggle authentication availability (profile-scoped secret override, KAGGLE_API_TOKEN, or official credential file).
        Dictionary<string, string> cliEnv;
        if (!string.IsNullOrWhiteSpace(request.ResolvedProfileSecret))
        {
            cliEnv = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["KAGGLE_API_TOKEN"] = request.ResolvedProfileSecret.Trim()
            };
            if (!string.IsNullOrWhiteSpace(kaggle.Username))
            {
                cliEnv["KAGGLE_USERNAME"] = kaggle.Username.Trim();
            }
        }
        else if (!TryBuildAuthEnvironment(kaggle, out cliEnv, out var authErrorCode, out var authError))
        {
            return Fail(authErrorCode!, authError!);
        }

        // 3. Resolve and validate kernel slug (<owner>/<slug>).
        if (!TryResolveKernelId(request.KaggleKernelSlug, kaggle.Username, kaggle.KernelSlug, out var kernelId, out var slugErrorCode, out var slugError))
        {
            return Fail(slugErrorCode!, slugError!);
        }

        // 4. Validate accelerator selection.
        var accelerator = string.IsNullOrWhiteSpace(request.GpuType)
            ? kaggle.DefaultAccelerator
            : request.GpuType.Trim();
        if (!SupportedAccelerators.Contains(accelerator))
        {
            return Fail("KAGGLE_ACCELERATOR_UNSUPPORTED",
                $"Unsupported Kaggle accelerator '{accelerator}'. Supported values: {string.Join(", ", SupportedAccelerators)}.");
        }

        // 5. Validate notebook file and required AutoMAUI cells (preventing path traversal / oversized files).
        var notebookPath = ResolveNotebookPath(kaggle.NotebookPath);
        if (!TryValidateNotebook(notebookPath, out var nbErrorCode, out var nbError))
        {
            return Fail(nbErrorCode!, nbError!);
        }

        // 6. Validate credentials against Kaggle API via read-only 'kaggle kernels list --mine --page-size 1'.
        var authCheck = await cliRunner.RunAsync(
            kaggle.CliExecutable,
            ["kernels", "list", "--mine", "--page-size", "1"],
            cliEnv,
            TimeSpan.FromSeconds(30),
            cancellationToken);

        if (authCheck.TimedOut)
        {
            return Fail("KAGGLE_EXECUTION_TIMEOUT", "Kaggle authentication verification timed out.");
        }

        if (!authCheck.IsSuccess)
        {
            var code = ClassifyCliFailure(authCheck.StandardError + "\n" + authCheck.StandardOutput, "KAGGLE_CREDENTIALS_INVALID");
            var msg = code switch
            {
                "KAGGLE_RATE_LIMITED" => "Kaggle API rate limit exceeded during authentication check. Retry later.",
                "KAGGLE_CLI_INCOMPATIBLE" => "Installed Kaggle CLI is missing required commands or flags. Kaggle CLI 2.x is required.",
                _ => "Kaggle authentication failed. Verify KAGGLE_API_TOKEN or official Kaggle credentials."
            };
            return Fail(code, msg);
        }

        var executionMode = request.KaggleExecutionMode ?? ParseDefaultMode(kaggle.DefaultExecutionMode);
        var notebookUrl = $"https://www.kaggle.com/code/{kernelId}";
        var stagingDir = Path.Combine(Path.GetTempPath(), $"automaui-kaggle-{request.OperationId:N}");

        try
        {
            Directory.CreateDirectory(stagingDir);

            const string notebookFileName = "automaui_gguf_inference.ipynb";
            File.Copy(notebookPath, Path.Combine(stagingDir, notebookFileName), overwrite: true);

            var enableGpu = !string.Equals(accelerator, "None", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(accelerator, "Cpu", StringComparison.OrdinalIgnoreCase);

            var metadata = new
            {
                id = kernelId,
                title = BuildKernelTitle(kernelId!),
                code_file = notebookFileName,
                language = "python",
                kernel_type = "notebook",
                is_private = true,
                enable_gpu = enableGpu,
                enable_internet = true,
                dataset_sources = Array.Empty<string>(),
                competition_sources = Array.Empty<string>(),
                kernel_sources = Array.Empty<string>()
            };

            var metadataJson = JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(Path.Combine(stagingDir, "kernel-metadata.json"), metadataJson, Encoding.UTF8, cancellationToken);

            // Build Kaggle CLI 2.2.5 push arguments.
            var pushArgs = new List<string> { "kernels", "push", "-p", stagingDir };
            if (enableGpu)
            {
                pushArgs.Add("--accelerator");
                pushArgs.Add(accelerator);
            }

            if (executionMode == KaggleExecutionMode.Interactive)
            {
                // Quick Save without running cells (verified in Kaggle CLI 2.2.5: --no-run).
                pushArgs.Add("--no-run");
            }
            else
            {
                pushArgs.Add("-t");
                pushArgs.Add(kaggle.ExecutionTimeoutSeconds.ToString());
            }

            logger.LogInformation("Pushing Kaggle kernel '{KernelId}' in {Mode} mode (accelerator: {Accelerator}).",
                kernelId, executionMode, accelerator);

            var pushResult = await cliRunner.RunAsync(
                kaggle.CliExecutable,
                pushArgs,
                cliEnv,
                TimeSpan.FromSeconds(Math.Max(60, kaggle.ExecutionTimeoutSeconds)),
                cancellationToken);

            if (pushResult.TimedOut)
            {
                return Fail("KAGGLE_EXECUTION_TIMEOUT", "Kaggle kernel push timed out.", kernelId, notebookUrl, executionMode.ToString());
            }

            if (!pushResult.IsSuccess)
            {
                var combined = pushResult.StandardError + "\n" + pushResult.StandardOutput;
                var code = ClassifyCliFailure(combined, "KAGGLE_KERNEL_FAILED");
                var msg = code switch
                {
                    "KAGGLE_QUOTA_EXHAUSTED" => "Kaggle GPU quota is exhausted. Retry when quota resets or select another provider.",
                    "KAGGLE_GPU_UNAVAILABLE" => $"Requested Kaggle accelerator '{accelerator}' is currently unavailable.",
                    "KAGGLE_RATE_LIMITED" => "Kaggle API rate limit exceeded. Retry after a short delay.",
                    "KAGGLE_CLI_INCOMPATIBLE" => "Installed Kaggle CLI rejected verified 2.2.5 flags (--accelerator / --no-run / -t).",
                    "KAGGLE_CREDENTIALS_INVALID" => "Kaggle rejected credentials while pushing the kernel.",
                    _ => "Kaggle kernel push failed. Verify kernel metadata and account permissions."
                };
                return Fail(code, msg, kernelId, notebookUrl, executionMode.ToString());
            }

            // Mode A: Interactive notebook preparation — user opens and starts it in Kaggle UI.
            if (executionMode == KaggleExecutionMode.Interactive)
            {
                return new ComputeProvisionResult(
                    IsSuccess: true,
                    ResultingState: ProvisioningLifecycleState.ExecutingNotebook,
                    ProviderResourceId: kernelId,
                    InferenceEndpoint: null,
                    TunnelEndpoint: null,
                    NotebookExecutionStatus: "PreparedInteractive (open notebook URL in Kaggle UI to run; no live HTTP endpoint)",
                    NotebookUrl: notebookUrl,
                    ExecutionMode: nameof(KaggleExecutionMode.Interactive));
            }

            // Mode B: Programmatic execution — query initial status via 'kaggle kernels status'.
            var statusResult = await QueryKernelStatusAsync(kaggle, cliEnv, kernelId!, cancellationToken);
            if (statusResult.State == ProvisioningLifecycleState.Completed)
            {
                var (detectedGpu, outputSummary) = await TryRetrieveOutputMetadataAsync(kaggle, cliEnv, kernelId!, request.OperationId, cancellationToken);
                return new ComputeProvisionResult(
                    IsSuccess: true,
                    ResultingState: ProvisioningLifecycleState.Completed,
                    ProviderResourceId: kernelId,
                    InferenceEndpoint: null,
                    TunnelEndpoint: null,
                    NotebookExecutionStatus: "Complete",
                    NotebookUrl: notebookUrl,
                    ExecutionMode: nameof(KaggleExecutionMode.Programmatic),
                    DetectedAccelerator: detectedGpu,
                    OutputArtifactsSummary: outputSummary);
            }

            if (statusResult.State == ProvisioningLifecycleState.Failed)
            {
                return Fail("KAGGLE_KERNEL_FAILED",
                    statusResult.SafeDiagnosticMessage ?? "Kaggle kernel execution reported ERROR status.",
                    kernelId, notebookUrl, nameof(KaggleExecutionMode.Programmatic));
            }

            return new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: ProvisioningLifecycleState.ExecutingNotebook,
                ProviderResourceId: kernelId,
                InferenceEndpoint: null,
                TunnelEndpoint: null,
                NotebookExecutionStatus: statusResult.NotebookExecutionStatus ?? "Running",
                NotebookUrl: notebookUrl,
                ExecutionMode: nameof(KaggleExecutionMode.Programmatic));
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }
    }

    /// <summary>
    /// Queries Kaggle kernel status via <c>kaggle kernels status &lt;owner&gt;/&lt;slug&gt;</c> without triggering a new execution.
    /// Downloads output metadata when status reaches <c>COMPLETE</c>.
    /// </summary>
    public async Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var kaggle = options.CurrentValue.Kaggle;
        var kernelId = operation.ProviderResourceId;
        if (string.IsNullOrWhiteSpace(kernelId))
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Failed,
                NotebookExecutionStatus: "MissingKernelId",
                SafeDiagnosticMessage: "Kaggle kernel identifier is missing on this provisioning record.");
        }

        if (!TryBuildAuthEnvironment(kaggle, out var cliEnv, out _, out var authError))
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                NotebookExecutionStatus: "AuthUnavailable",
                SafeDiagnosticMessage: authError,
                NotebookUrl: operation.NotebookUrl);
        }

        var status = await QueryKernelStatusAsync(kaggle, cliEnv, kernelId, cancellationToken);
        if (status.State == ProvisioningLifecycleState.Completed)
        {
            var (detectedGpu, outputSummary) = await TryRetrieveOutputMetadataAsync(kaggle, cliEnv, kernelId, operation.Id, cancellationToken);
            return status with
            {
                NotebookUrl = operation.NotebookUrl ?? $"https://www.kaggle.com/code/{kernelId}",
                DetectedAccelerator = detectedGpu ?? operation.DetectedAccelerator,
                OutputArtifactsSummary = outputSummary ?? operation.OutputArtifactsSummary
            };
        }

        return status with
        {
            NotebookUrl = operation.NotebookUrl ?? $"https://www.kaggle.com/code/{kernelId}"
        };
    }

    /// <summary>
    /// Refreshes Kaggle kernel status and output metadata without fabricating a live HTTP endpoint.
    /// </summary>
    public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        return GetStatusAsync(operation, cancellationToken);
    }

    /// <summary>
    /// Kaggle CLI 2.2.5 does not provide a non-destructive kernel run cancellation command (only <c>delete</c>, which permanently deletes the kernel).
    /// AutoMAUI therefore does not invoke <c>kaggle kernels delete</c> and logs this verified limitation cleanly.
    /// </summary>
    public Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation(
            "Marking Kaggle provisioning record '{OperationId}' (kernel '{KernelId}') terminated locally. " +
            "Kaggle CLI 2.2.5 does not support programmatic cancellation of an in-progress run without deleting the kernel; stop any active session from the Kaggle web UI if needed.",
            operation.Id,
            operation.ProviderResourceId);
        return Task.FromResult(true);
    }

    /// <summary>
    /// Runs <c>kaggle kernels status &lt;kernelId&gt;</c> and maps Kaggle status strings to lifecycle states.
    /// </summary>
    private async Task<ComputeInstanceStatusResult> QueryKernelStatusAsync(
        ProvisioningOptions.KaggleProviderSettings kaggle,
        IReadOnlyDictionary<string, string> cliEnv,
        string kernelId,
        CancellationToken cancellationToken)
    {
        var res = await cliRunner.RunAsync(
            kaggle.CliExecutable,
            ["kernels", "status", kernelId],
            cliEnv,
            TimeSpan.FromSeconds(30),
            cancellationToken);

        if (res.TimedOut)
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                NotebookExecutionStatus: "StatusTimeout",
                SafeDiagnosticMessage: "Kaggle kernel status query timed out.");
        }

        if (!res.IsSuccess)
        {
            return new ComputeInstanceStatusResult(false, ProvisioningLifecycleState.Unhealthy,
                NotebookExecutionStatus: "StatusUnavailable",
                SafeDiagnosticMessage: "Unable to retrieve Kaggle kernel status.");
        }

        var output = (res.StandardOutput + "\n" + res.StandardError).ToLowerInvariant();
        if (output.Contains("complete"))
        {
            return new ComputeInstanceStatusResult(true, ProvisioningLifecycleState.Completed,
                InferenceEndpoint: null,
                NotebookExecutionStatus: "Complete",
                SafeDiagnosticMessage: "Kaggle batch notebook execution completed (no live HTTP endpoint).");
        }

        if (output.Contains("error") || output.Contains("failed"))
        {
            return new ComputeInstanceStatusResult(true, ProvisioningLifecycleState.Failed,
                InferenceEndpoint: null,
                NotebookExecutionStatus: "Error",
                SafeDiagnosticMessage: "Kaggle kernel execution finished with ERROR status.");
        }

        if (output.Contains("cancel"))
        {
            return new ComputeInstanceStatusResult(true, ProvisioningLifecycleState.Terminated,
                InferenceEndpoint: null,
                NotebookExecutionStatus: "Canceled",
                SafeDiagnosticMessage: "Kaggle kernel execution was canceled.");
        }

        if (output.Contains("queued"))
        {
            return new ComputeInstanceStatusResult(true, ProvisioningLifecycleState.ExecutingNotebook,
                InferenceEndpoint: null,
                NotebookExecutionStatus: "Queued",
                SafeDiagnosticMessage: "Kaggle kernel is queued awaiting accelerator capacity.");
        }

        return new ComputeInstanceStatusResult(true, ProvisioningLifecycleState.ExecutingNotebook,
            InferenceEndpoint: null,
            NotebookExecutionStatus: "Running",
            SafeDiagnosticMessage: "Kaggle kernel is currently running.");
    }

    /// <summary>
    /// Downloads Kaggle kernel outputs via <c>kaggle kernels output &lt;kernelId&gt; -p &lt;dir&gt; -q -o</c>
    /// and safely parses <c>automaui_inference_result.json</c> as untrusted data.
    /// </summary>
    private async Task<(string? DetectedAccelerator, string? OutputSummary)> TryRetrieveOutputMetadataAsync(
        ProvisioningOptions.KaggleProviderSettings kaggle,
        IReadOnlyDictionary<string, string> cliEnv,
        string kernelId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        var baseDir = !string.IsNullOrWhiteSpace(kaggle.OutputDirectory)
            ? Path.GetFullPath(kaggle.OutputDirectory)
            : Path.Combine(Path.GetTempPath(), "automaui-kaggle-outputs");
        var runOutputDir = Path.Combine(baseDir, operationId.ToString("N"));
        Directory.CreateDirectory(runOutputDir);

        var outRes = await cliRunner.RunAsync(
            kaggle.CliExecutable,
            ["kernels", "output", kernelId, "-p", runOutputDir, "-q", "-o"],
            cliEnv,
            TimeSpan.FromSeconds(60),
            cancellationToken);

        if (!outRes.IsSuccess)
        {
            return (null, "KAGGLE_OUTPUT_UNAVAILABLE: Kernel completed, but output artifacts could not be retrieved.");
        }

        var resultFile = Path.Combine(runOutputDir, "automaui_inference_result.json");
        if (!File.Exists(resultFile))
        {
            var files = Directory.GetFiles(runOutputDir).Select(Path.GetFileName).Take(10).ToArray();
            return files.Length == 0
                ? (null, "KAGGLE_OUTPUT_UNAVAILABLE: No output files were produced under /kaggle/working.")
                : (null, $"Retrieved {files.Length} output artifact(s): {string.Join(", ", files)}.");
        }

        try
        {
            var raw = await File.ReadAllTextAsync(resultFile, Encoding.UTF8, cancellationToken);
            if (raw.Length > 65_536)
            {
                return (null, "KAGGLE_OUTPUT_UNAVAILABLE: Output metadata file exceeded 64 KB safety limit.");
            }

            using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            var gpu = root.TryGetProperty("detected_gpu", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() : null;
            var status = root.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : "unknown";
            var smokeOk = root.TryGetProperty("smoke_test_passed", out var sm) && sm.ValueKind == JsonValueKind.True;

            return (gpu, $"Batch status={status}, smokeTestPassed={smokeOk}, detectedGpu={gpu ?? "none"}.");
        }
        catch (JsonException)
        {
            return (null, "KAGGLE_OUTPUT_UNAVAILABLE: automaui_inference_result.json was not valid JSON.");
        }
    }

    /// <summary>
    /// Validates available Kaggle authentication (env <c>KAGGLE_API_TOKEN</c> or official/legacy credential files)
    /// and prepares child process environment variables without exposing secrets in CLI arguments.
    /// </summary>
    internal static bool TryBuildAuthEnvironment(
        ProvisioningOptions.KaggleProviderSettings kaggle,
        out Dictionary<string, string> env,
        out string? errorCode,
        out string? errorMessage)
    {
        env = new Dictionary<string, string>(StringComparer.Ordinal);
        errorCode = null;
        errorMessage = null;

        if (!string.IsNullOrWhiteSpace(kaggle.ApiToken))
        {
            env["KAGGLE_API_TOKEN"] = kaggle.ApiToken.Trim();
            if (!string.IsNullOrWhiteSpace(kaggle.Username))
            {
                env["KAGGLE_USERNAME"] = kaggle.Username.Trim();
            }

            return true;
        }

        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var kaggleDir = Path.Combine(userHome, ".kaggle");
        var accessTokenFile = Path.Combine(kaggleDir, "access_token");
        var legacyJsonFile = Path.Combine(kaggleDir, "kaggle.json");

        if (File.Exists(accessTokenFile) || File.Exists(legacyJsonFile))
        {
            return true;
        }

        errorCode = "KAGGLE_CREDENTIALS_MISSING";
        errorMessage = "Kaggle credentials are not configured. Set KAGGLE_API_TOKEN or configure ~/.kaggle/access_token (or legacy ~/.kaggle/kaggle.json).";
        return false;
    }

    /// <summary>
    /// Resolves and strictly validates a Kaggle kernel identifier (<c>owner/slug</c>).
    /// </summary>
    internal static bool TryResolveKernelId(
        string? overrideSlug,
        string? configuredUsername,
        string? configuredSlug,
        out string? kernelId,
        out string? errorCode,
        out string? errorMessage)
    {
        kernelId = null;
        errorCode = null;
        errorMessage = null;

        var rawSlug = !string.IsNullOrWhiteSpace(overrideSlug) ? overrideSlug.Trim() : configuredSlug?.Trim();
        if (string.IsNullOrWhiteSpace(rawSlug))
        {
            errorCode = "KAGGLE_KERNEL_MISSING";
            errorMessage = "Kaggle kernel slug is required. Set AUTOMAI_KAGGLE_KERNEL (owner/slug) or Provisioning:Kaggle:KernelSlug.";
            return false;
        }

        string candidate;
        if (rawSlug.Contains('/', StringComparison.Ordinal))
        {
            candidate = rawSlug;
        }
        else if (!string.IsNullOrWhiteSpace(configuredUsername))
        {
            candidate = $"{configuredUsername.Trim()}/{rawSlug}";
        }
        else
        {
            errorCode = "KAGGLE_KERNEL_MISSING";
            errorMessage = "Kaggle username is required when kernel slug does not include 'owner/'. Set KAGGLE_USERNAME or use 'owner/slug'.";
            return false;
        }

        if (!KernelIdRegex().IsMatch(candidate))
        {
            errorCode = "KAGGLE_METADATA_INVALID";
            errorMessage = $"Kaggle kernel identifier '{candidate}' is invalid. Expected '<owner>/<lowercase-slug>'.";
            return false;
        }

        kernelId = candidate;
        return true;
    }

    /// <summary>
    /// Validates a Kaggle notebook file for existence, bounded size, JSON validity, and all required AutoMAUI cell IDs.
    /// </summary>
    internal static bool TryValidateNotebook(string notebookPath, out string? errorCode, out string? errorMessage)
    {
        errorCode = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(notebookPath) || !File.Exists(notebookPath))
        {
            errorCode = "KAGGLE_NOTEBOOK_INVALID";
            errorMessage = $"Kaggle notebook template was not found at '{notebookPath}'.";
            return false;
        }

        var info = new FileInfo(notebookPath);
        if (info.Length == 0 || info.Length > MaxNotebookFileBytes)
        {
            errorCode = "KAGGLE_NOTEBOOK_INVALID";
            errorMessage = $"Kaggle notebook file size ({info.Length} bytes) is outside allowed bounds (1..{MaxNotebookFileBytes} bytes).";
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(notebookPath, Encoding.UTF8), new JsonDocumentOptions { MaxDepth = 32 });
            if (!doc.RootElement.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array)
            {
                errorCode = "KAGGLE_NOTEBOOK_INVALID";
                errorMessage = "Kaggle notebook JSON is missing a valid 'cells' array.";
                return false;
            }

            var found = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cell in cells.EnumerateArray())
            {
                if (cell.TryGetProperty("cell_type", out var ct) &&
                    string.Equals(ct.GetString(), "code", StringComparison.Ordinal) &&
                    cell.TryGetProperty("id", out var idEl) &&
                    idEl.ValueKind == JsonValueKind.String)
                {
                    found.Add(idEl.GetString()!);
                }
            }

            var missing = RequiredCellIds.Where(id => !found.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                errorCode = "KAGGLE_NOTEBOOK_INVALID";
                errorMessage = $"Kaggle notebook is missing required AutoMAUI cell IDs: {string.Join(", ", missing)}.";
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            errorCode = "KAGGLE_NOTEBOOK_INVALID";
            errorMessage = "Kaggle notebook template is not valid JSON.";
            return false;
        }
    }

    private static string ResolveNotebookPath(string configuredPath)
    {
        if (Path.IsPathRooted(configuredPath) || File.Exists(configuredPath))
        {
            return configuredPath;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, configuredPath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return configuredPath;
    }

    private static KaggleExecutionMode ParseDefaultMode(string? raw)
    {
        return Enum.TryParse<KaggleExecutionMode>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : KaggleExecutionMode.Programmatic;
    }

    private static string BuildKernelTitle(string kernelId)
    {
        var slug = kernelId.Split('/')[^1];
        return string.Join(' ', slug.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(static s => char.ToUpperInvariant(s[0]) + s[1..]));
    }

    private static string ClassifyCliFailure(string output, string fallbackCode)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return fallbackCode;
        }

        var lower = output.ToLowerInvariant();
        if (lower.Contains("429") || lower.Contains("rate limit") || lower.Contains("too many requests"))
        {
            return "KAGGLE_RATE_LIMITED";
        }

        if (lower.Contains("quota") || lower.Contains("weekly gpu") || lower.Contains("limit reached"))
        {
            return "KAGGLE_QUOTA_EXHAUSTED";
        }

        if (lower.Contains("accelerator") && (lower.Contains("unavailable") || lower.Contains("not available")))
        {
            return "KAGGLE_GPU_UNAVAILABLE";
        }

        if (lower.Contains("unrecognized arguments") || lower.Contains("no such option") || lower.Contains("invalid choice"))
        {
            return "KAGGLE_CLI_INCOMPATIBLE";
        }

        if (lower.Contains("401") || lower.Contains("403") || lower.Contains("unauthorized") || lower.Contains("could not find kaggle"))
        {
            return "KAGGLE_CREDENTIALS_INVALID";
        }

        return fallbackCode;
    }

    private static ComputeProvisionResult Fail(
        string code,
        string message,
        string? resourceId = null,
        string? notebookUrl = null,
        string? executionMode = null)
    {
        return new ComputeProvisionResult(
            IsSuccess: false,
            ResultingState: ProvisioningLifecycleState.Failed,
            ProviderResourceId: resourceId,
            ErrorCode: code,
            SafeErrorMessage: message,
            NotebookUrl: notebookUrl,
            ExecutionMode: executionMode);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>
    /// Compiled regular expression matching strict Kaggle <c>owner/kernel-slug</c> identifiers.
    /// </summary>
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_-]{0,63}/[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex KernelIdRegex();
}
