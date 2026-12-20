using System.Text;
using System.Text.Json;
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
internal sealed class ColabNotebookComputeProvider(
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

    /// <summary>
    /// Gets the provider kind (<see cref="ComputeProviderKind.GoogleColab"/>).
    /// </summary>
    public ComputeProviderKind ProviderKind => ComputeProviderKind.GoogleColab;

    /// <summary>
    /// Validates Colab ADC credentials, required secrets, and notebook structure, allocates a Colab GPU runtime,
    /// executes the inference notebook, and extracts the dynamically generated Cloudflare Quick Tunnel endpoint.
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

        // 2. Validate notebook file and required cell IDs.
        var notebookPath = ResolveNotebookPath(colab.NotebookPath);
        if (!TryValidateNotebook(notebookPath, out var notebookError))
        {
            return new ComputeProvisionResult(
                IsSuccess: false,
                ResultingState: ProvisioningLifecycleState.Failed,
                ErrorCode: "COLAB_NOTEBOOK_INVALID",
                SafeErrorMessage: notebookError);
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
                    SafeErrorMessage: "Google Colab ADC authentication was rejected or expired. Refresh ADC credentials using scripts/start.sh --reset.");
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

            // 6. Execute notebook passing secrets strictly via child process environment variables (never in logs).
            var execEnv = new Dictionary<string, string>(baseEnv, StringComparer.Ordinal)
            {
                ["HF_TOKEN"] = hfToken,
                ["AUTOMAI_COLAB_API_KEY"] = apiKey,
                ["HF_REPO_ID"] = request.ModelRepoId,
                ["HF_FILENAME"] = request.ModelFilename,
                ["AUTOMAI_CONTEXT_SIZE"] = request.ContextSize.ToString(),
                ["AUTOMAI_GPU_LAYERS"] = request.GpuLayers.ToString()
            };

            var execResult = await cliRunner.RunAsync(
                colab.CliExecutable,
                ["--auth=adc", "exec", "-s", sessionName, "--file", notebookPath, "--timeout", colab.ExecutionTimeoutSeconds.ToString()],
                execEnv,
                timeout,
                cancellationToken);

            if (execResult.TimedOut)
            {
                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: "TimedOut",
                    ErrorCode: "COLAB_EXECUTION_TIMEOUT",
                    SafeErrorMessage: $"Colab notebook execution timed out after {colab.ExecutionTimeoutSeconds}s.");
            }

            if (!execResult.IsSuccess)
            {
                var combined = execResult.StandardError + "\n" + execResult.StandardOutput;
                var code = ClassifyCliFailure(combined, "COLAB_NOTEBOOK_EXECUTION_FAILED");
                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: "Failed",
                    ErrorCode: code,
                    SafeErrorMessage: code == "COLAB_UNSUPPORTED_CLI_OPTION"
                        ? "Installed google-colab-cli rejected one or more CLI options. Verify CLI version compatibility."
                        : "Colab notebook execution failed. Inspect cell outputs in Colab for non-secret diagnostics.");
            }

            // 7. Extract dynamic Cloudflare Quick Tunnel URL from CLI output or fallback to configured endpoint.
            var combinedOutput = execResult.StandardOutput + "\n" + execResult.StandardError;
            string? endpoint = null;
            if (CloudflareTunnelHelper.TryExtractQuickTunnelUrl(combinedOutput, out var discovered))
            {
                endpoint = discovered;
            }
            else if (!string.IsNullOrWhiteSpace(colab.Endpoint) &&
                     Uri.TryCreate(colab.Endpoint, UriKind.Absolute, out _))
            {
                endpoint = colab.Endpoint.Trim().TrimEnd('/');
            }

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                return new ComputeProvisionResult(
                    false,
                    ProvisioningLifecycleState.Failed,
                    ProviderResourceId: sessionName,
                    NotebookExecutionStatus: "CompletedNoEndpoint",
                    ErrorCode: "COLAB_ENDPOINT_NOT_FOUND",
                    SafeErrorMessage: "Colab notebook finished executing, but no Cloudflare Quick Tunnel endpoint URL was published.");
            }

            return new ComputeProvisionResult(
                IsSuccess: true,
                ResultingState: ProvisioningLifecycleState.EstablishingTunnel,
                ProviderResourceId: sessionName,
                InferenceEndpoint: endpoint,
                TunnelEndpoint: endpoint,
                NotebookExecutionStatus: "Completed");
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
    /// Validates base64-encoded Google ADC JSON or an existing <c>GOOGLE_APPLICATION_CREDENTIALS</c> file.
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
            byte[] decoded;
            try
            {
                decoded = Convert.FromBase64String(authBase64.Trim());
            }
            catch (FormatException)
            {
                error = "AUTOMAI_COLAB_AUTH_B64 is not valid base64.";
                return false;
            }

            if (!IsValidAdcJson(decoded))
            {
                error = "AUTOMAI_COLAB_AUTH_B64 decoded JSON is missing required 'refresh_token' or 'client_id' fields.";
                return false;
            }

            var path = Path.Combine(Path.GetTempPath(), $"automaui-colab-adc-{Guid.NewGuid():N}.json");
            File.WriteAllBytes(path, decoded);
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

        error = "Google Colab ADC credentials are not configured. Set AUTOMAI_COLAB_AUTH_B64 or GOOGLE_APPLICATION_CREDENTIALS.";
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
    /// Validates that the configured Colab notebook exists and defines all required AutoMAUI cell identifiers.
    /// </summary>
    internal static bool TryValidateNotebook(string notebookPath, out string? error)
    {
        error = null;
        if (!File.Exists(notebookPath))
        {
            error = $"Colab notebook was not found at '{notebookPath}'.";
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(notebookPath, Encoding.UTF8));
            if (!doc.RootElement.TryGetProperty("cells", out var cells) || cells.ValueKind != JsonValueKind.Array)
            {
                error = "Colab notebook JSON is missing a valid 'cells' array.";
                return false;
            }

            var foundIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cell in cells.EnumerateArray())
            {
                if (cell.TryGetProperty("cell_type", out var ct) &&
                    string.Equals(ct.GetString(), "code", StringComparison.Ordinal) &&
                    cell.TryGetProperty("id", out var idEl) &&
                    idEl.ValueKind == JsonValueKind.String)
                {
                    foundIds.Add(idEl.GetString()!);
                }
            }

            var missing = RequiredCellIds.Where(id => !foundIds.Contains(id)).ToArray();
            if (missing.Length > 0)
            {
                error = $"Colab notebook is missing required cell IDs: {string.Join(", ", missing)}.";
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            error = "Colab notebook file is not valid JSON.";
            return false;
        }
    }

    /// <summary>
    /// Resolves a configured notebook path deterministically against <see cref="AppContext.BaseDirectory"/> and its ancestors
    /// without depending on the process current working directory.
    /// When not found, returns the expected resolved path for actionable diagnostics.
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
