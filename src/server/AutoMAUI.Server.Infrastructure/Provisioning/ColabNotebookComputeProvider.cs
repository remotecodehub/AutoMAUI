using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Provisioning;

/// <summary>
/// First-class Google Colab notebook compute provider reusing <c>docs/server/colab/automaui_gguf_inference.ipynb</c>
/// and the supported <c>google-colab-cli</c> (<c>colab --auth=adc</c>) workflow without storing or logging secrets.
/// </summary>
/// <param name="cliRunner">Bounded process runner for invoking <c>colab</c> CLI commands.</param>
/// <param name="options">Configured provisioning options.</param>
/// <param name="logger">Structured logger (never logs credentials or tokens).</param>
/// <param name="scopeFactory">Optional scope factory for dynamic per-profile secret resolution on status/termination calls.</param>
internal sealed partial class ColabNotebookComputeProvider(
    ICliProcessRunner cliRunner,
    IOptionsMonitor<ProvisioningOptions> options,
    ILogger<ColabNotebookComputeProvider> logger,
    IServiceScopeFactory? scopeFactory = null) : IComputeProvider
{
    /// <summary>
    /// Required notebook code cell identifiers matching <c>scripts/start.sh</c>.
    /// </summary>
    internal static readonly string[] RequiredCellIds =
    [
        "automaui-colab-config",
        "automaui-colab-install",
        "automaui-colab-model",
        "automaui-colab-start-server",
        "automaui-colab-tunnel",
        "automaui-colab-verify"
    ];

    /// <summary>Cell identifier for the manual shutdown cell excluded during automated startup execution.</summary>
    private const string ManualShutdownCellId = "automaui-colab-shutdown";

    /// <summary>Matches <c>[CELL:cell-id]</c> diagnostic markers emitted by notebook cells.</summary>
    [GeneratedRegex(@"\[CELL:(?<cellId>[a-zA-Z0-9_-]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex CellMarkerRegex();

    /// <summary>Matches common secret-bearing patterns (Bearer tokens, Hugging Face tokens, Google OAuth refresh tokens).</summary>
    [GeneratedRegex(@"(Bearer\s+\S+|hf_[A-Za-z0-9]{8,}|1//[A-Za-z0-9_\-]{10,}|ya29\.[A-Za-z0-9_\-\.]{10,})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitivePatternRegex();

    /// <summary>
    /// Gets the provider kind (<see cref="ComputeProviderKind.GoogleColab"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.GoogleColab;

    /// <summary>
    /// Validates Colab ADC credentials, required secrets, and notebook structure, allocates a Colab GPU runtime,
    /// executes the startup cells of the inference notebook (excluding manual shutdown), and extracts the
    /// dynamically generated Cloudflare Quick Tunnel endpoint with rich secret-free diagnostics.
    /// </summary>
    public async Task<ComputeProvisionResult> ProvisionAsync(
        ComputeProvisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = options.CurrentValue;
        var colab = settings.Colab;
        var sessionName = string.IsNullOrWhiteSpace(request.ColabSessionName)
            ? colab.DefaultSessionName
            : request.ColabSessionName.Trim();
        var gpuType = string.IsNullOrWhiteSpace(request.GpuType)
            ? colab.DefaultGpuType
            : request.GpuType.Trim();

        // 1. Validate required runtime secrets BEFORE attempting notebook execution.
        var hfToken = settings.HuggingFaceToken;
        var apiKey = !string.IsNullOrWhiteSpace(colab.ApiKey) ? colab.ApiKey : settings.InferenceApiKey;
        if (string.IsNullOrWhiteSpace(hfToken) || string.IsNullOrWhiteSpace(apiKey))
        {
            return new ComputeProvisionResult(
                IsSuccess: false,
                ResultingState: ProvisioningLifecycleState.Failed,
                ErrorCode: "COLAB_SECRETS_MISSING",
                SafeErrorMessage: "Required secrets HF_TOKEN and AUTOMAI_COLAB_API_KEY (or AUTOMAI_INFERENCE_API_KEY) must be configured before provisioning Colab.");
        }

        // 2. Validate notebook file, UTF-8 encoding (no BOM), JSON/nbformat schema, and required cell IDs BEFORE allocating Colab.
        var notebookPath = ResolveNotebookPath(colab.NotebookPath);
        var sourceValidation = ColabNotebookValidator.ValidateFile(notebookPath, RequiredCellIds, rejectUtf8Bom: true);
        if (!sourceValidation.IsValid)
        {
            logger.LogWarning(
                "Colab notebook pre-flight validation failed (Code={ErrorCode}, Path={NotebookPath}, Bytes={Bytes}, Sha256={Sha256}, HasBom={HasBom}): {Message}",
                sourceValidation.ErrorCode ?? "COLAB_NOTEBOOK_INVALID",
                sourceValidation.ResolvedPath,
                sourceValidation.ByteLength,
                sourceValidation.Sha256 ?? "none",
                sourceValidation.HasUtf8Bom,
                sourceValidation.ErrorMessage);

            return new ComputeProvisionResult(
                IsSuccess: false,
                ResultingState: ProvisioningLifecycleState.Failed,
                ErrorCode: "COLAB_NOTEBOOK_INVALID",
                SafeErrorMessage: sourceValidation.ErrorMessage,
                OutputArtifactsSummary: BuildDiagnosticHeader(
                    cliVersion: "not-checked",
                    commandCategory: "preflight-validate",
                    notebookPath: sourceValidation.ResolvedPath,
                    notebookBytes: sourceValidation.ByteLength,
                    notebookSha256: sourceValidation.Sha256,
                    exitCode: null,
                    scope: "local",
                    detail: $"validation_code={sourceValidation.ErrorCode}; has_bom={sourceValidation.HasUtf8Bom}"));
        }

        // 3. Validate Google ADC authentication (profile-scoped secret override, never falling back to global when a profile is bound).
        string? effectiveAuthBase64;
        if (request.ProviderProfileId.HasValue)
        {
            if (string.IsNullOrWhiteSpace(request.ResolvedProfileSecret))
            {
                return new ComputeProvisionResult(
                    IsSuccess: false,
                    ResultingState: ProvisioningLifecycleState.Failed,
                    ErrorCode: "COLAB_PROFILE_SECRET_UNAVAILABLE",
                    SafeErrorMessage: "The bound Google Colab provider profile secret could not be resolved. No automatic fallback to global credentials is performed.");
            }

            effectiveAuthBase64 = request.ResolvedProfileSecret;
        }
        else
        {
            effectiveAuthBase64 = colab.AuthBase64;
        }

        string? tempAdcPath = null;
        ColabExecutionNotebookArtifact? execArtifact = null;
        string[] secretsToRedact = [hfToken, apiKey, effectiveAuthBase64 ?? string.Empty];
        var cliVersion = "unknown";

        try
        {
            if (!TryPrepareAdcFile(effectiveAuthBase64, out var adcPath, out tempAdcPath, out var authError))
            {
                return new ComputeProvisionResult(
                    IsSuccess: false,
                    ResultingState: ProvisioningLifecycleState.Failed,
                    ErrorCode: "COLAB_AUTH_INVALID",
                    SafeErrorMessage: authError);
            }

            var baseEnv = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GOOGLE_APPLICATION_CREDENTIALS"] = adcPath!
            };

            var timeout = TimeSpan.FromSeconds(colab.ExecutionTimeoutSeconds);

            // 3b. Best-effort CLI version probe (google-colab-cli uses `colab version`, not `--version`).
            cliVersion = await ProbeCliVersionAsync(colab.CliExecutable, baseEnv, cancellationToken);

            // 4. Verify Colab CLI authentication without exposing credentials.
            var authCheck = await cliRunner.RunAsync(
                colab.CliExecutable,
                ["--auth=adc", "sessions"],
                baseEnv,
                TimeSpan.FromSeconds(30),
                cancellationToken);

            if (authCheck.TimedOut)
            {
                return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed, ErrorCode: "COLAB_AUTH_TIMEOUT", SafeErrorMessage: "Colab authentication validation timed out.");
            }

            if (!authCheck.IsSuccess)
            {
                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ErrorCode: ClassifyCliFailure(authCheck.StandardError, "COLAB_AUTH_INVALID"),
                    SafeErrorMessage: "Google Colab ADC authentication was rejected or expired. Reauthenticate the Colab profile in Provider Profiles.");
            }

            // 5. Ensure Colab GPU session exists (allocate if needed).
            var statusCheck = await cliRunner.RunAsync(
                colab.CliExecutable,
                ["--auth=adc", "status", "-s", sessionName],
                baseEnv,
                TimeSpan.FromSeconds(30),
                cancellationToken);

            if (!statusCheck.IsSuccess)
            {
                logger.LogInformation("Allocating Google Colab runtime session '{Session}' with GPU '{Gpu}'.", sessionName, gpuType);
                var allocResult = await cliRunner.RunAsync(
                    colab.CliExecutable,
                    ["--auth=adc", "new", "--gpu", gpuType, "-s", sessionName],
                    baseEnv,
                    TimeSpan.FromSeconds(90),
                    cancellationToken);

                if (allocResult.TimedOut)
                {
                    return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed, ProviderResourceId: sessionName, ErrorCode: "COLAB_ALLOCATION_TIMEOUT", SafeErrorMessage: "Timed out waiting for Google Colab GPU runtime allocation.");
                }

                if (!allocResult.IsSuccess)
                {
                    var code = ClassifyCliFailure(allocResult.StandardError + "\n" + allocResult.StandardOutput, "COLAB_ALLOCATION_FAILED");
                    var msg = code == "COLAB_GPU_QUOTA_EXHAUSTED"
                        ? $"Google Colab GPU quota is exhausted or '{gpuType}' is currently unavailable. Retry later or select another provider."
                        : "Failed to allocate Google Colab runtime session.";
                    return new ComputeProvisionResult(false, ProvisioningLifecycleState.Failed, ProviderResourceId: sessionName, ErrorCode: code, SafeErrorMessage: msg);
                }
            }

            // 6. Prepare an immutable, BOM-free UTF-8 execution copy of the notebook excluding the manual shutdown cell
            //    (automaui-colab-shutdown) and verify the exact written bytes + SHA-256 before invoking `colab exec`.
            execArtifact = ColabNotebookValidator.CreateExecutionArtifact(
                notebookPath,
                ManualShutdownCellId,
                RequiredCellIds);

            logger.LogInformation(
                "Prepared verified Colab execution notebook (CliVersion={CliVersion}, SourcePath={SourcePath}, SourceSha256={SourceSha256}, ExecBytes={ExecBytes}, ExecSha256={ExecSha256}, Cells={CellCount}).",
                cliVersion,
                execArtifact.SourceNotebookPath,
                execArtifact.SourceSha256,
                execArtifact.ExecutionByteLength,
                execArtifact.ExecutionSha256,
                execArtifact.ExecutedCellCount);

            // Pass secrets and model settings both via remote kernel --env flags (required by google-colab-cli)
            // and child process environment, without ever logging secret values.
            var execEnv = new Dictionary<string, string>(baseEnv, StringComparer.Ordinal)
            {
                ["HF_TOKEN"] = hfToken,
                ["AUTOMAI_COLAB_API_KEY"] = apiKey,
                ["HF_REPO_ID"] = request.ModelRepoId,
                ["HF_FILENAME"] = request.ModelFilename,
                ["AUTOMAI_CONTEXT_SIZE"] = request.ContextSize.ToString(),
                ["AUTOMAI_GPU_LAYERS"] = request.GpuLayers.ToString()
            };

            var execArgs = new List<string>
            {
                "--auth=adc",
                "exec",
                "-s", sessionName,
                "--file", execArtifact.ExecutionNotebookPath,
                "--timeout", colab.ExecutionTimeoutSeconds.ToString(),
                "--env", $"HF_TOKEN={hfToken}",
                "--env", $"AUTOMAI_COLAB_API_KEY={apiKey}",
                "--env", $"HF_REPO_ID={request.ModelRepoId}",
                "--env", $"HF_FILENAME={request.ModelFilename}",
                "--env", $"AUTOMAI_CONTEXT_SIZE={request.ContextSize}",
                "--env", $"AUTOMAI_GPU_LAYERS={request.GpuLayers}"
            };

            if (!string.IsNullOrWhiteSpace(request.ModelRevision))
            {
                execEnv["HF_REVISION"] = request.ModelRevision;
                execArgs.Add("--env");
                execArgs.Add($"HF_REVISION={request.ModelRevision}");
            }

            var execResult = await cliRunner.RunAsync(
                colab.CliExecutable,
                execArgs,
                execEnv,
                timeout,
                cancellationToken);

            // Parse `<stem>_output.ipynb` written by google-colab-cli before cleanup to recover exact cell errors & markers.
            var outputDiag = ColabNotebookValidator.TryParseOutputNotebook(
                execArtifact.ExpectedOutputNotebookPath,
                secretsToRedact,
                SanitizeDiagnosticText);

            var combinedOutput = execResult.StandardOutput + "\n" + execResult.StandardError;
            var sanitizedOutput = SanitizeDiagnosticText(combinedOutput, secretsToRedact);
            var combinedForAnalysis = string.IsNullOrWhiteSpace(outputDiag?.SanitizedStreamExcerpt)
                ? sanitizedOutput
                : sanitizedOutput + "\n" + outputDiag.SanitizedStreamExcerpt;

            if (execResult.TimedOut)
            {
                var lastCell = outputDiag?.FailingCellId
                    ?? (outputDiag?.ExecutedCellIds.Count > 0 ? outputDiag.ExecutedCellIds[^1] : null)
                    ?? ExtractLastExecutedCellId(combinedForAnalysis);

                var diagSummary = BuildDiagnosticHeader(
                    cliVersion,
                    commandCategory: "exec",
                    notebookPath: execArtifact.SourceNotebookPath,
                    notebookBytes: execArtifact.ExecutionByteLength,
                    notebookSha256: execArtifact.ExecutionSha256,
                    exitCode: execResult.ExitCode,
                    scope: "remote",
                    detail: $"timeout={colab.ExecutionTimeoutSeconds}s; cell={lastCell ?? "unknown"}; {combinedForAnalysis}");

                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: lastCell is null ? "TimedOut" : $"TimedOut:{lastCell}",
                    ErrorCode: "COLAB_EXECUTION_TIMEOUT",
                    SafeErrorMessage: lastCell is null
                        ? $"Colab notebook execution timed out after {colab.ExecutionTimeoutSeconds}s."
                        : $"Colab notebook execution timed out after {colab.ExecutionTimeoutSeconds}s while running cell '{lastCell}'.",
                    OutputArtifactsSummary: TruncateForSummary(diagSummary));
            }

            if (!execResult.IsSuccess)
            {
                var (errorCode, failingCell, failureScope, safeMessage) = AnalyzeNotebookFailure(combinedForAnalysis, outputDiag);
                logger.LogWarning(
                    "Google Colab notebook execution failed in session '{Session}' (Scope={Scope}, Code={ErrorCode}, Cell={CellId}, CellIndex={CellIndex}, ExceptionType={ExceptionType}, ExitCode={ExitCode}, CliVersion={CliVersion}, NotebookSha256={Sha256}): {Diagnostic}",
                    sessionName,
                    failureScope,
                    errorCode,
                    failingCell ?? "unknown",
                    outputDiag?.FailingCellIndex,
                    outputDiag?.ExceptionType ?? "unknown",
                    execResult.ExitCode,
                    cliVersion,
                    execArtifact.ExecutionSha256,
                    safeMessage);

                var detailParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(failingCell))
                {
                    detailParts.Add($"cell={failingCell}");
                }
                if (outputDiag?.FailingCellIndex is not null)
                {
                    detailParts.Add($"cell_index={outputDiag.FailingCellIndex.Value}");
                }
                if (!string.IsNullOrWhiteSpace(outputDiag?.ExceptionType))
                {
                    detailParts.Add($"exception={outputDiag.ExceptionType}");
                }
                if (!string.IsNullOrWhiteSpace(outputDiag?.SanitizedTraceback))
                {
                    detailParts.Add(outputDiag.SanitizedTraceback);
                }
                else if (!string.IsNullOrWhiteSpace(combinedForAnalysis))
                {
                    detailParts.Add(combinedForAnalysis);
                }

                var diagSummary = BuildDiagnosticHeader(
                    cliVersion,
                    commandCategory: "exec",
                    notebookPath: execArtifact.SourceNotebookPath,
                    notebookBytes: execArtifact.ExecutionByteLength,
                    notebookSha256: execArtifact.ExecutionSha256,
                    exitCode: execResult.ExitCode,
                    scope: failureScope,
                    detail: string.Join(" | ", detailParts));

                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: failingCell is null ? "Failed" : $"Failed:{failingCell}",
                    ErrorCode: errorCode,
                    SafeErrorMessage: safeMessage,
                    OutputArtifactsSummary: TruncateForSummary(diagSummary));
            }

            // 7. Extract verified endpoint from AUTOMAUI_READY marker (preferred), output notebook, or verified CLI output.
            string? endpoint = null;
            if (!string.IsNullOrWhiteSpace(outputDiag?.ReadyEndpoint))
            {
                endpoint = outputDiag.ReadyEndpoint;
            }
            else if (ColabNotebookValidator.TryExtractReadyMarker(combinedForAnalysis, out var readyEndpoint, out _))
            {
                endpoint = readyEndpoint;
            }
            else if (CloudflareTunnelHelper.TryExtractQuickTunnelUrl(combinedForAnalysis, out var discovered))
            {
                endpoint = discovered;
            }
            else if (!string.IsNullOrWhiteSpace(colab.Endpoint) &&
                     Uri.TryCreate(colab.Endpoint, UriKind.Absolute, out _))
            {
                endpoint = colab.Endpoint.Trim().TrimEnd('/');
            }

            var successDiag = BuildDiagnosticHeader(
                cliVersion,
                commandCategory: "exec",
                notebookPath: execArtifact.SourceNotebookPath,
                notebookBytes: execArtifact.ExecutionByteLength,
                notebookSha256: execArtifact.ExecutionSha256,
                exitCode: execResult.ExitCode,
                scope: "remote",
                detail: combinedForAnalysis);

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: "CompletedNoEndpoint",
                    ErrorCode: "COLAB_ENDPOINT_NOT_FOUND",
                    SafeErrorMessage: "Colab notebook finished executing, but no verified Cloudflare Quick Tunnel endpoint URL was published.",
                    OutputArtifactsSummary: TruncateForSummary(successDiag));
            }

            return new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: ProvisioningLifecycleState.EstablishingTunnel,
                ProviderResourceId: sessionName,
                InferenceEndpoint: endpoint,
                TunnelEndpoint: endpoint,
                NotebookExecutionStatus: "Completed",
                OutputArtifactsSummary: TruncateForSummary(successDiag));
        }
        finally
        {
            if (tempAdcPath is not null && File.Exists(tempAdcPath))
            {
                try { File.Delete(tempAdcPath); } catch (IOException) { }
            }

            if (execArtifact is not null)
            {
                if (File.Exists(execArtifact.ExecutionNotebookPath))
                {
                    try { File.Delete(execArtifact.ExecutionNotebookPath); } catch (IOException) { }
                }

                if (File.Exists(execArtifact.ExpectedOutputNotebookPath))
                {
                    try { File.Delete(execArtifact.ExpectedOutputNotebookPath); } catch (IOException) { }
                }
            }
        }
    }

    /// <summary>
    /// Queries Colab session status without triggering notebook provisioning (matching <c>scripts/start.sh --status</c>).
    /// </summary>
    public async Task<ComputeInstanceStatusResult> GetStatusAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var colab = options.CurrentValue.Colab;
        var sessionName = operation.NotebookSessionName ?? operation.ProviderResourceId ?? colab.DefaultSessionName;

        string? tempAdcPath = null;
        try
        {
            var (resolvedAuthBase64, profileError) = await ResolveOperationAuthBase64Async(operation, colab, cancellationToken);
            if (profileError is not null)
            {
                return new ComputeInstanceStatusResult(
                    IsReachable: false,
                    State: ProvisioningLifecycleState.Unhealthy,
                    InferenceEndpoint: operation.InferenceEndpoint,
                    TunnelEndpoint: operation.TunnelEndpoint,
                    NotebookExecutionStatus: "AuthUnavailable",
                    SafeDiagnosticMessage: profileError);
            }

            if (!TryPrepareAdcFile(resolvedAuthBase64, out var adcPath, out tempAdcPath, out var authError))
            {
                return new ComputeInstanceStatusResult(
                    IsReachable: false,
                    State: ProvisioningLifecycleState.Unhealthy,
                    InferenceEndpoint: operation.InferenceEndpoint,
                    TunnelEndpoint: operation.TunnelEndpoint,
                    NotebookExecutionStatus: "AuthUnavailable",
                    SafeDiagnosticMessage: authError);
            }

            var env = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GOOGLE_APPLICATION_CREDENTIALS"] = adcPath!
            };

            var statusResult = await cliRunner.RunAsync(
                colab.CliExecutable,
                ["--auth=adc", "status", "-s", sessionName],
                env,
                TimeSpan.FromSeconds(20),
                cancellationToken);

            if (!statusResult.IsSuccess)
            {
                return new ComputeInstanceStatusResult(
                    IsReachable: false,
                    State: ProvisioningLifecycleState.Unhealthy,
                    InferenceEndpoint: operation.InferenceEndpoint,
                    TunnelEndpoint: operation.TunnelEndpoint,
                    NotebookExecutionStatus: "Disconnected",
                    SafeDiagnosticMessage: $"Colab session '{sessionName}' is disconnected or expired. Re-provision manually when ready.");
            }

            return new ComputeInstanceStatusResult(
                IsReachable: true,
                State: operation.State == ProvisioningLifecycleState.Ready
                    ? ProvisioningLifecycleState.Ready
                    : ProvisioningLifecycleState.StartingInference,
                InferenceEndpoint: operation.InferenceEndpoint,
                TunnelEndpoint: operation.TunnelEndpoint,
                NotebookExecutionStatus: "Connected",
                SafeDiagnosticMessage: $"Colab session '{sessionName}' is connected.");
        }
        finally
        {
            if (tempAdcPath is not null && File.Exists(tempAdcPath))
            {
                try { File.Delete(tempAdcPath); } catch (IOException) { }
            }
        }
    }

    /// <summary>
    /// Refreshes Colab session status and checks for updated tunnel endpoint metadata.
    /// </summary>
    public Task<ComputeInstanceStatusResult> RefreshEndpointAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        return GetStatusAsync(operation, cancellationToken);
    }

    /// <summary>
    /// Explicitly terminates the Colab session via <c>colab --auth=adc stop -s &lt;session&gt;</c>.
    /// </summary>
    public async Task<bool> TerminateAsync(
        ProvisioningOperation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var colab = options.CurrentValue.Colab;
        var sessionName = operation.NotebookSessionName ?? operation.ProviderResourceId ?? colab.DefaultSessionName;

        string? tempAdcPath = null;
        try
        {
            var (resolvedAuthBase64, profileError) = await ResolveOperationAuthBase64Async(operation, colab, cancellationToken);
            if (profileError is not null)
            {
                return false;
            }

            if (!TryPrepareAdcFile(resolvedAuthBase64, out var adcPath, out tempAdcPath, out _))
            {
                return false;
            }

            var env = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GOOGLE_APPLICATION_CREDENTIALS"] = adcPath!
            };

            var stopResult = await cliRunner.RunAsync(
                colab.CliExecutable,
                ["--auth=adc", "stop", "-s", sessionName],
                env,
                TimeSpan.FromSeconds(30),
                cancellationToken);

            return stopResult.IsSuccess;
        }
        finally
        {
            if (tempAdcPath is not null && File.Exists(tempAdcPath))
            {
                try { File.Delete(tempAdcPath); } catch (IOException) { }
            }
        }
    }

    /// <summary>
    /// Creates a temporary BOM-free UTF-8 copy of the notebook excluding the manual shutdown cell
    /// (<c>automaui-colab-shutdown</c>) so automated provisioning leaves <c>llama-server</c> and <c>cloudflared</c> running.
    /// </summary>
    internal static string PrepareExecutionNotebookWithoutShutdown(string sourceNotebookPath)
    {
        return ColabNotebookValidator
            .CreateExecutionArtifact(sourceNotebookPath, ManualShutdownCellId, RequiredCellIds)
            .ExecutionNotebookPath;
    }

    /// <summary>
    /// Analyzes sanitized Colab CLI output and optional <c>_output.ipynb</c> diagnostics to identify the failing cell ID,
    /// failure scope (<c>local</c> vs <c>remote</c>), stable error code, and actionable non-secret diagnostic message.
    /// </summary>
    internal static (string ErrorCode, string? FailingCellId, string FailureScope, string SafeMessage) AnalyzeNotebookFailure(
        string sanitizedOutput,
        ColabOutputNotebookDiagnostic? outputDiag = null)
    {
        var cellId = outputDiag?.FailingCellId
            ?? (outputDiag?.ExecutedCellIds.Count > 0 ? outputDiag.ExecutedCellIds[^1] : null)
            ?? ExtractLastExecutedCellId(sanitizedOutput);
        var lower = sanitizedOutput.ToLowerInvariant();
        var structuredCode = outputDiag?.StructuredErrorCode ?? ColabNotebookValidator.TryExtractStructuredErrorCode(sanitizedOutput);

        var errorLine = !string.IsNullOrWhiteSpace(outputDiag?.ExceptionType) && !string.IsNullOrWhiteSpace(outputDiag.ExceptionValue)
            ? $"{outputDiag.ExceptionType}: {outputDiag.ExceptionValue}"
            : ExtractPrimaryErrorLine(sanitizedOutput);

        var isLocalCliError =
            lower.Contains("notjsonerror") ||
            lower.Contains("notebook does not appear to be json") ||
            lower.Contains("unrecognized arguments") ||
            lower.Contains("unknown option") ||
            lower.Contains("no such option") ||
            lower.Contains("no such file or directory") ||
            lower.Contains("invalid_grant");

        var scope = isLocalCliError && outputDiag?.FailingCellId is null ? "local" : "remote";

        string code;
        if (!string.IsNullOrWhiteSpace(structuredCode))
        {
            code = structuredCode;
        }
        else if (lower.Contains("notjsonerror") || lower.Contains("notebook does not appear to be json"))
        {
            code = "COLAB_NOTEBOOK_INVALID";
        }
        else if (lower.Contains("unrecognized arguments") || lower.Contains("unknown option") || lower.Contains("no such option"))
        {
            code = "COLAB_UNSUPPORTED_CLI_OPTION";
        }
        else if (lower.Contains("quota") || lower.Contains("usage limit") || lower.Contains("cannot connect to gpu"))
        {
            code = "COLAB_GPU_QUOTA_EXHAUSTED";
        }
        else if (lower.Contains("invalid_grant") || lower.Contains("unauthorized") || lower.Contains("required credentials are missing"))
        {
            code = "COLAB_AUTH_INVALID";
        }
        else if (cellId == "automaui-colab-install" || lower.Contains("modulenotfounderror") || lower.Contains("no compatible llama.cpp") || lower.Contains("llama-server executable was not found"))
        {
            code = "COLAB_DEPENDENCY_MISSING";
        }
        else if (cellId == "automaui-colab-model" || lower.Contains("hf_hub_download") || lower.Contains("repositorynotfounderror") || lower.Contains("entrynotfounderror"))
        {
            code = "COLAB_MODEL_DOWNLOAD_FAILED";
        }
        else if (cellId == "automaui-colab-start-server" || lower.Contains("llama-server exited early") || lower.Contains("llama-server did not become ready"))
        {
            code = "COLAB_SERVER_STARTUP_FAILED";
        }
        else if (cellId == "automaui-colab-tunnel" || lower.Contains("cloudflared exited early") || lower.Contains("temporary https tunnel url"))
        {
            code = "COLAB_TUNNEL_FAILED";
        }
        else if (cellId == "automaui-colab-verify" || lower.Contains("public inference endpoint failed") || lower.Contains("nameresolutionerror") || lower.Contains("gaierror") || lower.Contains("transient tunnel"))
        {
            code = "COLAB_DNS_OR_READINESS_FAILED";
        }
        else
        {
            code = "COLAB_NOTEBOOK_EXECUTION_FAILED";
        }

        var cellPrefix = string.IsNullOrWhiteSpace(cellId)
            ? (scope == "local" ? "Local Colab CLI failed: " : string.Empty)
            : $"Cell '{cellId}' failed: ";
        var detail = string.IsNullOrWhiteSpace(errorLine)
            ? "Colab notebook execution failed. Inspect non-secret diagnostic summary for details."
            : errorLine;

        return (code, cellId, scope, $"{cellPrefix}{detail}");
    }

    /// <summary>
    /// Best-effort probe of the installed <c>google-colab-cli</c> version via <c>colab version</c>.
    /// </summary>
    private async Task<string> ProbeCliVersionAsync(
        string cliExecutable,
        IReadOnlyDictionary<string, string> env,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await cliRunner.RunAsync(
                cliExecutable,
                ["version"],
                env,
                TimeSpan.FromSeconds(10),
                cancellationToken);

            if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                return "unknown";
            }

            var line = result.StandardOutput
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault();

            if (string.IsNullOrWhiteSpace(line))
            {
                return "unknown";
            }

            return line.StartsWith("Version:", StringComparison.OrdinalIgnoreCase)
                ? line["Version:".Length..].Trim()
                : line;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "unknown";
        }
    }

    /// <summary>
    /// Formats a structured, secret-free diagnostic summary header with CLI version, notebook hash/size, exit code, and scope.
    /// </summary>
    private static string BuildDiagnosticHeader(
        string cliVersion,
        string commandCategory,
        string notebookPath,
        long notebookBytes,
        string? notebookSha256,
        int? exitCode,
        string scope,
        string? detail)
    {
        var shortHash = string.IsNullOrWhiteSpace(notebookSha256)
            ? "none"
            : (notebookSha256.Length > 16 ? notebookSha256[..16] : notebookSha256);
        var fileName = string.IsNullOrWhiteSpace(notebookPath) ? "unknown" : Path.GetFileName(notebookPath);
        var header = $"[colab-diag cli={cliVersion} cmd={commandCategory} scope={scope} exit={(exitCode?.ToString() ?? "n/a")} file={fileName} bytes={notebookBytes} sha256={shortHash}]";
        return string.IsNullOrWhiteSpace(detail) ? header : $"{header} {detail.Trim()}";
    }

    /// <summary>
    /// Redacts all known secret values and common token formats from diagnostic output.
    /// </summary>
    internal static string SanitizeDiagnosticText(string? rawText, IEnumerable<string> secrets)
    {
        if (string.IsNullOrEmpty(rawText))
        {
            return string.Empty;
        }

        var result = rawText;
        foreach (var secret in secrets)
        {
            if (!string.IsNullOrWhiteSpace(secret) && secret.Length >= 4)
            {
                result = result.Replace(secret, "[REDACTED]", StringComparison.Ordinal);
            }
        }

        result = SensitivePatternRegex().Replace(result, "[REDACTED]");
        return result;
    }

    /// <summary>Extracts the last <c>[CELL:...]</c> marker seen in the output.</summary>
    private static string? ExtractLastExecutedCellId(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var matches = CellMarkerRegex().Matches(text);
        return matches.Count > 0 ? matches[^1].Groups["cellId"].Value : null;
    }

    /// <summary>Extracts the most informative non-empty error line from Python/CLI output.</summary>
    private static string? ExtractPrimaryErrorLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i];
            if (line.Contains("Error:", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Exception:", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("missing", StringComparison.OrdinalIgnoreCase))
            {
                return line.Length > 360 ? line[..360] + "..." : line;
            }
        }

        var last = lines.Length > 0 ? lines[^1] : null;
        return last is not null && last.Length > 360 ? last[..360] + "..." : last;
    }

    /// <summary>Truncates sanitized diagnostic output to fit safely inside persistence limits.</summary>
    private static string? TruncateForSummary(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= 950 ? trimmed : trimmed[^950..];
    }

    /// <summary>
    /// Dynamically resolves the Google Colab ADC credentials for an existing operation.
    /// When <see cref="ProvisioningOperation.ProviderProfileId"/> is set, strictly uses that profile's secret
    /// and never falls back to global <see cref="ProvisioningOptions.ColabProviderSettings.AuthBase64"/>.
    /// </summary>
    private async Task<(string? AuthBase64, string? Error)> ResolveOperationAuthBase64Async(
        ProvisioningOperation operation,
        ProvisioningOptions.ColabProviderSettings colab,
        CancellationToken cancellationToken)
    {
        if (!operation.ProviderProfileId.HasValue)
        {
            return (colab.AuthBase64, null);
        }

        if (scopeFactory is null)
        {
            return (null, "Provider profile secret resolver is unavailable; refusing to fall back to global Colab credentials.");
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var profileRepo = scope.ServiceProvider.GetService<IProviderProfileRepository>();
        var secretResolver = scope.ServiceProvider.GetService<ISecretReferenceResolver>();
        if (profileRepo is null || secretResolver is null)
        {
            return (null, "Provider profile repository or secret resolver is unavailable; refusing to fall back to global Colab credentials.");
        }

        var profile = await profileRepo.GetByIdAsync(operation.ProviderProfileId.Value, cancellationToken);
        if (profile is null)
        {
            return (null, $"Bound Colab provider profile '{operation.ProviderProfileId.Value}' no longer exists; refusing to fall back to global Colab credentials.");
        }

        if (!profile.IsEnabled)
        {
            return (null, $"Bound Colab provider profile '{profile.DisplayName}' is disabled; refusing to fall back to global Colab credentials.");
        }

        var resolved = await secretResolver.ResolveAsync(profile.SecretReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(resolved))
        {
            return (null, $"Secret reference '{profile.SecretReference}' for Colab profile '{profile.DisplayName}' could not be resolved.");
        }

        return (resolved, null);
    }

    /// <summary>
    /// Validates base64-encoded Google ADC JSON (or raw ADC JSON) or an existing <c>GOOGLE_APPLICATION_CREDENTIALS</c> file.
    /// </summary>
    internal static bool TryPrepareAdcFile(
        string? authBase64,
        out string? adcPath,
        out string? tempFileToCleanup,
        out string? error)
    {
        adcPath = null;
        tempFileToCleanup = null;
        error = null;

        if (!string.IsNullOrWhiteSpace(authBase64))
        {
            var trimmed = authBase64.Trim();
            byte[] decoded;
            if (trimmed.StartsWith('{'))
            {
                decoded = Encoding.UTF8.GetBytes(trimmed);
            }
            else
            {
                try
                {
                    decoded = Convert.FromBase64String(trimmed);
                }
                catch (FormatException)
                {
                    error = "AUTOMAI_COLAB_AUTH_B64 is not valid base64 or raw ADC JSON.";
                    return false;
                }
            }

            if (!IsValidAdcJson(decoded))
            {
                error = "Colab ADC JSON is missing required 'refresh_token' or 'client_id' fields.";
                return false;
            }

            var path = Path.Combine(Path.GetTempPath(), $"automaui-colab-adc-{Guid.NewGuid():N}.json");
            File.WriteAllBytes(path, decoded);
            if (!OperatingSystem.IsWindows())
            {
                try
                {
                    File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
                catch (IOException)
                {
                }
            }

            adcPath = path;
            tempFileToCleanup = path;
            return true;
        }

        var existingEnvPath = Environment.GetEnvironmentVariable("GOOGLE_APPLICATION_CREDENTIALS");
        if (!string.IsNullOrWhiteSpace(existingEnvPath) && File.Exists(existingEnvPath))
        {
            var bytes = File.ReadAllBytes(existingEnvPath);
            if (IsValidAdcJson(bytes))
            {
                adcPath = existingEnvPath;
                return true;
            }
        }

        error = "Google Colab ADC credentials are not configured. Set AUTOMAI_COLAB_AUTH_B64 or configure a Colab Provider Profile.";
        return false;
    }

    /// <summary>
    /// Validates that decoded ADC JSON contains <c>refresh_token</c> and <c>client_id</c>.
    /// </summary>
    private static bool IsValidAdcJson(byte[] jsonBytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonBytes);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("refresh_token", out var rt) && rt.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(rt.GetString()) &&
                   root.TryGetProperty("client_id", out var cid) && cid.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(cid.GetString());
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Validates that the configured Colab notebook exists, is BOM-free valid UTF-8 nbformat v4 JSON,
    /// and defines all required non-empty AutoMAUI code cell identifiers.
    /// </summary>
    internal static bool TryValidateNotebook(string notebookPath, out string? error)
    {
        var result = ColabNotebookValidator.ValidateFile(notebookPath, RequiredCellIds, rejectUtf8Bom: true);
        error = result.ErrorMessage;
        return result.IsValid;
    }

    /// <summary>
    /// Resolves a configured notebook path deterministically against <see cref="AppContext.BaseDirectory"/> and its ancestors
    /// without depending on the process current working directory.
    /// </summary>
    internal static string ResolveNotebookPath(string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return string.Empty;
        }

        var trimmed = configuredPath.Trim();
        if (Path.IsPathRooted(trimmed))
        {
            return Path.GetFullPath(trimmed);
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, trimmed);
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }

            dir = dir.Parent;
        }

        if (File.Exists(trimmed))
        {
            return Path.GetFullPath(trimmed);
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, trimmed));
    }

    /// <summary>
    /// Classifies common Colab CLI stderr/stdout failure signatures into stable machine-readable error codes.
    /// </summary>
    private static string ClassifyCliFailure(string output, string fallbackCode)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return fallbackCode;
        }

        var lower = output.ToLowerInvariant();
        if (lower.Contains("quota") || lower.Contains("usage limit") || lower.Contains("cannot connect to gpu"))
        {
            return "COLAB_GPU_QUOTA_EXHAUSTED";
        }

        if (lower.Contains("unrecognized arguments") || lower.Contains("unknown option") || lower.Contains("no such option"))
        {
            return "COLAB_UNSUPPORTED_CLI_OPTION";
        }

        if (lower.Contains("unauthorized") || lower.Contains("invalid_grant") || lower.Contains("expired"))
        {
            return "COLAB_AUTH_INVALID";
        }

        return fallbackCode;
    }
}
