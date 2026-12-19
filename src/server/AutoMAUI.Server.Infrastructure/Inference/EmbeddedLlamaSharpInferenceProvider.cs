using System.Collections.Concurrent;
using System.Text;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;
using LLama;
using LLama.Abstractions;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Embedded in-process GGUF inference provider powered by LLamaSharp with explicit CPU, CUDA 12, and Vulkan backend selection.
/// </summary>
internal sealed class EmbeddedLlamaSharpInferenceProvider : IInferenceProvider, IAsyncDisposable, IDisposable
{
    /// <summary>
    /// Standard GBNF grammar constraining generation output to a valid JSON object.
    /// </summary>
    private const string JsonObjectGbnfGrammar = """
        root   ::= object
        value  ::= object | array | string | number | ("true" | "false" | "null") ws
        object ::=
          "{" ws (
                    string ":" ws value
            ("," ws string ":" ws value)*
          )? "}" ws
        array  ::=
          "[" ws (
                    value
            ("," ws value)*
          )? "]" ws
        string ::=
          "\"" (
            [^"\\\x7F\x00-\x1F] |
            "\\" (["\\bfnrt] | "u" [0-9a-fA-F]{4})
          )* "\"" ws
        number ::= ("-"? ([0-9] | [1-9] [0-9]{0,15})) ("." [0-9]+)? ([eE] [-+]? [0-9] [1-9]{0,15})? ws
        ws ::= | " " | "\n" [ \t]{0,20}
        """;

    /// <summary>
    /// Process-wide lock synchronizing one-time <see cref="NativeLibraryConfig"/> configuration and backend verification.
    /// </summary>
    private static readonly Lock NativeConfigLock = new();

    /// <summary>
    /// Tracks the backend name locked into LLamaSharp's process-global native library loader, if already initialized.
    /// </summary>
    private static string? s_configuredNativeBackend;

    /// <summary>
    /// Tracks the resolved LLamaSharp native library type name selected for this process.
    /// </summary>
    private static string? s_resolvedNativeLibraryType;

    /// <summary>
    /// Captures bounded native llama.cpp backend/offload diagnostic lines emitted during model initialization.
    /// </summary>
    private static readonly ConcurrentQueue<string> s_nativeDiagnostics = new();

    /// <summary>
    /// Configured inference options including embedded GGUF model parameters.
    /// </summary>
    private readonly IOptions<InferenceOptions> _options;

    /// <summary>
    /// Time provider supplying UTC timestamps for lifecycle transitions.
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Structured logger for safe lifecycle diagnostics.
    /// </summary>
    private readonly ILogger<EmbeddedLlamaSharpInferenceProvider> _logger;

    /// <summary>
    /// Lock protecting status snapshot fields.
    /// </summary>
    private readonly Lock _stateLock = new();

    /// <summary>
    /// Gate serializing model load, unload, and disposal operations.
    /// </summary>
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

    /// <summary>
    /// Gate bounding concurrent inference calls and enabling safe drain before model disposal.
    /// </summary>
    private readonly SemaphoreSlim _inferenceGate;

    /// <summary>
    /// Maximum number of permits owned by <see cref="_inferenceGate"/>.
    /// </summary>
    private readonly int _maxConcurrency;

    /// <summary>
    /// Loaded LLamaSharp model weights, or <see langword="null"/> when unloaded.
    /// </summary>
    private LLamaWeights? _weights;

    /// <summary>
    /// Active model parameters used to create stateless inference executors.
    /// </summary>
    private ModelParams? _modelParams;

    /// <summary>
    /// Current lifecycle state; initialized lazily as <see cref="InferenceProviderState.Stopped"/>.
    /// </summary>
    private InferenceProviderState _state = InferenceProviderState.Stopped;

    /// <summary>
    /// Timestamp of the latest lifecycle transition.
    /// </summary>
    private DateTimeOffset? _lastTransitionAtUtc;

    /// <summary>
    /// Safe diagnostic message associated with the current lifecycle state.
    /// </summary>
    private string? _safeMessage = "Embedded GGUF provider is idle and has not been warmed up.";

    /// <summary>
    /// Indicates whether the provider has been disposed.
    /// </summary>
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmbeddedLlamaSharpInferenceProvider"/> class.
    /// </summary>
    /// <param name="options">The configured inference options.</param>
    /// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
    /// <param name="logger">The structured logger for lifecycle diagnostics.</param>
    public EmbeddedLlamaSharpInferenceProvider(
        IOptions<InferenceOptions> options,
        TimeProvider timeProvider,
        ILogger<EmbeddedLlamaSharpInferenceProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
        _maxConcurrency = Math.Max(1, options.Value.MaxConcurrentRequests);
        _inferenceGate = new SemaphoreSlim(_maxConcurrency, _maxConcurrency);
        _lastTransitionAtUtc = timeProvider.GetUtcNow();
    }

    /// <summary>
    /// Gets the logical provider name.
    /// </summary>
    public string ProviderName => InferenceOptions.EmbeddedLlamaSharpProvider;

    /// <summary>
    /// Gets the static capability profile of the embedded GGUF provider.
    /// </summary>
    public InferenceProviderCapabilities Capabilities { get; } = new(
        SupportsStructuredJson: true,
        SupportsWarmUp: true,
        SupportsStatusCheck: true);

    /// <summary>
    /// Gets the resolved native LLamaSharp backend type name after warm-up (for diagnostics and tests).
    /// </summary>
    internal string? ResolvedNativeBackendType { get; private set; }

    /// <summary>
    /// Gets a value indicating whether warm-up fell back to CPU when a GPU backend was requested.
    /// </summary>
    internal bool UsedCpuFallback { get; private set; }

    /// <summary>
    /// Gets the ggml backend device names enumerated by the loaded native library (for diagnostics and tests).
    /// </summary>
    internal IReadOnlyList<string> AvailableDevices { get; private set; } = [];

    /// <summary>
    /// Gets the captured native llama.cpp backend/offload diagnostic lines from the most recent initialization.
    /// </summary>
    internal static IReadOnlyList<string> NativeDiagnostics => s_nativeDiagnostics.ToArray();

    /// <summary>
    /// Returns the cached lifecycle status without loading the GGUF model.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status query.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SnapshotStatus());
    }

    /// <summary>
    /// Configures the selected native backend and loads the configured local GGUF model lazily and idempotently.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels model loading.</param>
    /// <returns>The resulting <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Transition(InferenceProviderState.Stopped, "Embedded GGUF provider has been disposed.");
        }

        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return Transition(InferenceProviderState.Stopped, "Embedded GGUF provider has been disposed.");
            }

            if (_weights is not null && _state == InferenceProviderState.Ready)
            {
                return SnapshotStatus();
            }

            var embedded = _options.Value.Embedded;
            var modelPath = embedded.ModelPath?.Trim();

            if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            {
                _logger.LogWarning("Configured embedded GGUF model file was not found.");
                return Transition(
                    InferenceProviderState.Unavailable,
                    "Configured GGUF model file was not found at the specified path.");
            }

            Transition(InferenceProviderState.Starting, $"Preparing embedded LLamaSharp runtime ({embedded.Backend}).");

            var (backendReady, resolvedTypeName, usedFallback, backendError) = ConfigureNativeBackend(embedded);
            ResolvedNativeBackendType = resolvedTypeName;
            UsedCpuFallback = usedFallback;

            if (!backendReady)
            {
                _logger.LogWarning("Requested LLamaSharp backend '{Backend}' is unavailable: {Reason}", embedded.Backend, backendError);
                return Transition(
                    InferenceProviderState.Unavailable,
                    backendError ?? $"Requested native backend '{embedded.Backend}' is unavailable.");
            }

            Transition(InferenceProviderState.LoadingModel, "Loading local GGUF model into memory.");

            NativeLogConfig.llama_log_set(CaptureNativeLog);

            var effectiveGpuLayers = string.Equals(embedded.Backend, EmbeddedGgufOptions.CpuBackend, StringComparison.OrdinalIgnoreCase) || usedFallback
                ? 0
                : embedded.GpuLayerCount;

            var modelParams = new ModelParams(modelPath)
            {
                ContextSize = embedded.ContextSize,
                GpuLayerCount = effectiveGpuLayers,
                Threads = embedded.Threads,
                MainGpu = embedded.MainGpu ?? 0,
                SplitMode = effectiveGpuLayers > 0 ? GPUSplitMode.None : GPUSplitMode.Layer
            };

            var loadedWeights = await LLamaWeights.LoadFromFileAsync(modelParams, cancellationToken);

            _weights = loadedWeights;
            _modelParams = modelParams;
            AvailableDevices = EnumerateAvailableDevices();

            var readyMessage = usedFallback
                ? $"Embedded GGUF model loaded on CPU fallback (requested '{embedded.Backend}' backend unavailable)."
                : $"Embedded GGUF model is loaded and ready on '{embedded.Backend}' ({resolvedTypeName}).";

            _logger.LogInformation(
                "Loaded embedded GGUF model '{ModelName}' (backend={Backend}, native={NativeType}, devices=[{Devices}], context={ContextSize}, gpuLayers={GpuLayerCount}, mainGpu={MainGpu}, threads={Threads}, fallback={UsedFallback}).",
                ResolveModelDisplayName(),
                embedded.Backend,
                resolvedTypeName,
                string.Join(", ", AvailableDevices),
                embedded.ContextSize,
                effectiveGpuLayers,
                modelParams.MainGpu,
                modelParams.Threads,
                usedFallback);

            return Transition(InferenceProviderState.Ready, readyMessage);
        }
        catch (OperationCanceledException)
        {
            Transition(InferenceProviderState.Failed, "Embedded GGUF model loading was canceled or timed out.");
            throw;
        }
        catch (Exception exception) when (IsNativeBackendUnavailable(exception))
        {
            _logger.LogError(exception, "Native LLamaSharp backend library is unavailable.");
            return Transition(
                InferenceProviderState.Unavailable,
                "Required native LLamaSharp backend library is unavailable for this platform.");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load embedded GGUF model.");
            return Transition(
                InferenceProviderState.Failed,
                "Embedded GGUF model failed to load.");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Explicitly unloads the loaded GGUF model after draining active inference requests.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels waiting to unload.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/>.</returns>
    public async Task<InferenceProviderStatus> UnloadAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken);
        try
        {
            if (_weights is null)
            {
                return Transition(InferenceProviderState.Stopped, "Embedded GGUF model is not loaded.");
            }

            await DrainInferencePermitsAsync(cancellationToken);
            try
            {
                _weights.Dispose();
                _weights = null;
                _modelParams = null;
            }
            finally
            {
                _inferenceGate.Release(_maxConcurrency);
            }

            _logger.LogInformation("Unloaded embedded GGUF model.");
            return Transition(InferenceProviderState.Stopped, "Embedded GGUF model was unloaded.");
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Executes bounded, cancellation-aware structured JSON generation against the loaded GGUF model.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>A <see cref="StructuredGenerationResult"/> with raw JSON or a safe error.</returns>
    public async Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_disposed)
        {
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.Unavailable,
                "Embedded GGUF provider has been disposed.");
        }

        await _inferenceGate.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.Unavailable,
                    "Embedded GGUF provider has been disposed.");
            }

            var weights = _weights;
            var modelParams = _modelParams;
            if (weights is null || modelParams is null)
            {
                return StructuredGenerationResult.Failure(
                    InferenceErrorKind.Unavailable,
                    "Embedded GGUF model is not loaded. Call warm-up before requesting generation.");
            }

            var settings = _options.Value;
            var embedded = settings.Embedded;
            var prompt = BuildStructuredPrompt(request);

            var samplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = embedded.Temperature,
                TopP = embedded.TopP,
                Grammar = embedded.UseJsonGrammar ? new Grammar(JsonObjectGbnfGrammar, "root") : null
            };

            if (embedded.Seed.HasValue)
            {
                samplingPipeline.Seed = embedded.Seed.Value;
            }

            var inferenceParams = new InferenceParams
            {
                MaxTokens = embedded.MaxTokens,
                SamplingPipeline = samplingPipeline,
                AntiPrompts = ["\nUser:", "\nSystem:"]
            };

            var executor = new StatelessExecutor(weights, modelParams, _logger);
            var builder = new StringBuilder();
            var maxChars = request.MaxOutputCharacters;

            await foreach (var token in executor.InferAsync(prompt, inferenceParams, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                builder.Append(token);

                var currentText = builder.ToString();
                if (Encoding.UTF8.GetByteCount(currentText) > settings.MaxResponseBytes)
                {
                    return StructuredGenerationResult.Failure(
                        InferenceErrorKind.ResponseTooLarge,
                        $"Inference response exceeded the maximum allowed size of {settings.MaxResponseBytes} bytes.");
                }

                if (maxChars.HasValue && currentText.Length > maxChars.Value)
                {
                    return StructuredGenerationResult.Failure(
                        InferenceErrorKind.ResponseTooLarge,
                        $"Inference response exceeded the requested limit of {maxChars.Value} characters.");
                }
            }

            var output = builder.ToString().Trim();
            return StructuredGenerationResult.Success(output, ResolveModelDisplayName());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Embedded GGUF structured generation failed.");
            return StructuredGenerationResult.Failure(
                InferenceErrorKind.ProviderFailure,
                "Embedded GGUF model failed while generating structured output.");
        }
        finally
        {
            _inferenceGate.Release();
        }
    }

    /// <summary>
    /// Asynchronously drains active inferences and disposes loaded native GGUF resources.
    /// </summary>
    /// <returns>A value task representing asynchronous disposal.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _lifecycleGate.WaitAsync();
        try
        {
            await DrainInferencePermitsAsync(CancellationToken.None);
            _weights?.Dispose();
            _weights = null;
            _modelParams = null;
            Transition(InferenceProviderState.Stopped, "Embedded GGUF provider disposed.");
        }
        finally
        {
            _lifecycleGate.Release();
            _lifecycleGate.Dispose();
            _inferenceGate.Dispose();
        }
    }

    /// <summary>
    /// Synchronously disposes loaded native GGUF resources during host shutdown.
    /// </summary>
    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    /// <summary>
    /// Configures LLamaSharp's native library loader explicitly for the requested backend and verifies the resolved library via <c>DryRun</c>.
    /// </summary>
    /// <param name="embedded">The embedded GGUF configuration options.</param>
    /// <returns>A tuple describing readiness, resolved native library type name, whether CPU fallback occurred, and any safe error.</returns>
    private static (bool IsReady, string? ResolvedTypeName, bool UsedFallback, string? ErrorMessage) ConfigureNativeBackend(
        EmbeddedGgufOptions embedded)
    {
        var requested = (embedded.Backend ?? EmbeddedGgufOptions.CpuBackend).Trim();

        lock (NativeConfigLock)
        {
            if (s_configuredNativeBackend is not null)
            {
                if (!string.Equals(s_configuredNativeBackend, requested, StringComparison.OrdinalIgnoreCase))
                {
                    return (
                        false,
                        s_resolvedNativeLibraryType,
                        false,
                        $"Native backend '{s_configuredNativeBackend}' is already loaded in this process; cannot switch to '{requested}' without restarting the process.");
                }

                return EvaluateResolvedLibrary(requested, s_resolvedNativeLibraryType, embedded.AllowCpuFallback);
            }

            var isCuda = string.Equals(requested, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase);
            var isVulkan = string.Equals(requested, EmbeddedGgufOptions.VulkanBackend, StringComparison.OrdinalIgnoreCase);

            var config = NativeLibraryConfig.LLama
                .WithCuda(isCuda)
                .WithVulkan(isVulkan)
                .WithAutoFallback(!isCuda && !isVulkan || embedded.AllowCpuFallback)
                .WithLogCallback(CaptureNativeLog);

            if (isCuda)
            {
                config.WithSelectingPolicy(new Cuda12NativeLibrarySelectingPolicy());
            }

            INativeLibrary? selected = null;
            var dryRunOk = NativeLibraryConfig.LLama.DryRun(out selected);
            var resolvedTypeName = selected?.GetType().Name;

            if (!dryRunOk || selected is null)
            {
                return (
                    false,
                    resolvedTypeName,
                    false,
                    $"Requested native LLamaSharp backend '{requested}' is unavailable on this host.");
            }

            s_configuredNativeBackend = requested;
            s_resolvedNativeLibraryType = resolvedTypeName;

            return EvaluateResolvedLibrary(requested, resolvedTypeName, embedded.AllowCpuFallback);
        }
    }

    /// <summary>
    /// Verifies that the native library selected by LLamaSharp matches the requested backend or explicitly reports CPU fallback.
    /// </summary>
    /// <param name="requested">The requested backend name.</param>
    /// <param name="resolvedTypeName">The selected <see cref="INativeLibrary"/> implementation type name.</param>
    /// <param name="allowCpuFallback">Whether CPU fallback is permitted.</param>
    /// <returns>The evaluated readiness tuple.</returns>
    private static (bool IsReady, string? ResolvedTypeName, bool UsedFallback, string? ErrorMessage) EvaluateResolvedLibrary(
        string requested,
        string? resolvedTypeName,
        bool allowCpuFallback)
    {
        var isCudaRequested = string.Equals(requested, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase);
        var isVulkanRequested = string.Equals(requested, EmbeddedGgufOptions.VulkanBackend, StringComparison.OrdinalIgnoreCase);
        var resolvedIsCuda = resolvedTypeName?.Contains("Cuda", StringComparison.OrdinalIgnoreCase) == true;
        var resolvedIsVulkan = resolvedTypeName?.Contains("Vulkan", StringComparison.OrdinalIgnoreCase) == true;

        if (isCudaRequested && !resolvedIsCuda)
        {
            return allowCpuFallback
                ? (true, resolvedTypeName, true, null)
                : (false, resolvedTypeName, false, "CUDA 12 backend was requested, but LLamaSharp could not resolve a CUDA native library.");
        }

        if (isVulkanRequested && !resolvedIsVulkan)
        {
            return allowCpuFallback
                ? (true, resolvedTypeName, true, null)
                : (false, resolvedTypeName, false, "Vulkan backend was requested, but LLamaSharp could not resolve a Vulkan native library.");
        }

        return (true, resolvedTypeName, false, null);
    }

    /// <summary>
    /// Enumerates ggml backend device diagnostics reported by the loaded native library.
    /// </summary>
    /// <returns>The list of captured device diagnostic entries.</returns>
    private static IReadOnlyList<string> EnumerateAvailableDevices()
    {
        var count = (int)NativeApi.ggml_backend_dev_count();
        var devices = s_nativeDiagnostics
            .Where(line =>
                line.Contains("ggml_cuda_init", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("ggml_vulkan", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Device ", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("offloaded", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        devices.Insert(0, $"ggml_backend_dev_count={count}");
        return devices;
    }

    /// <summary>
    /// Captures bounded native llama.cpp backend/offload diagnostic lines without storing prompt content.
    /// </summary>
    /// <param name="level">The native log level.</param>
    /// <param name="message">The native log message.</param>
    private static void CaptureNativeLog(LLamaLogLevel level, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var trimmed = message.Trim();
        if (string.Equals(Environment.GetEnvironmentVariable("AUTOMAI_GGUF_VERBOSE"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"[llama.cpp/{level}] {trimmed}");
        }

        if (level is LLamaLogLevel.Error or LLamaLogLevel.Warning ||
            trimmed.Contains("offload", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("CUDA", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Vulkan", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("ggml_", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("device", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("backend", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("layer", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("MiB", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("buffer size", StringComparison.OrdinalIgnoreCase))
        {
            s_nativeDiagnostics.Enqueue(trimmed);
            while (s_nativeDiagnostics.Count > 200)
            {
                s_nativeDiagnostics.TryDequeue(out _);
            }
        }
    }

    /// <summary>
    /// Acquires all inference concurrency permits so active generations finish before unloading or disposing weights.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels waiting for active inferences.</param>
    /// <returns>A task representing the drain operation.</returns>
    private async Task DrainInferencePermitsAsync(CancellationToken cancellationToken)
    {
        var acquired = 0;
        try
        {
            for (; acquired < _maxConcurrency; acquired++)
            {
                await _inferenceGate.WaitAsync(cancellationToken);
            }
        }
        catch
        {
            if (acquired > 0)
            {
                _inferenceGate.Release(acquired);
            }

            throw;
        }
    }

    /// <summary>
    /// Captures a thread-safe snapshot of the current lifecycle status.
    /// </summary>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    private InferenceProviderStatus SnapshotStatus()
    {
        lock (_stateLock)
        {
            return new InferenceProviderStatus(
                ProviderName,
                _state,
                ResolveModelDisplayName(),
                Capabilities,
                _lastTransitionAtUtc,
                _safeMessage);
        }
    }

    /// <summary>
    /// Updates lifecycle state and timestamp atomically and returns the resulting snapshot.
    /// </summary>
    /// <param name="nextState">The next lifecycle state.</param>
    /// <param name="safeMessage">A safe diagnostic message.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/>.</returns>
    private InferenceProviderStatus Transition(InferenceProviderState nextState, string? safeMessage)
    {
        lock (_stateLock)
        {
            _state = nextState;
            _lastTransitionAtUtc = _timeProvider.GetUtcNow();
            _safeMessage = safeMessage;

            return new InferenceProviderStatus(
                ProviderName,
                _state,
                ResolveModelDisplayName(),
                Capabilities,
                _lastTransitionAtUtc,
                _safeMessage);
        }
    }

    /// <summary>
    /// Resolves a safe display model name (configured <see cref="InferenceOptions.ModelId"/> or filename only, never full host path).
    /// </summary>
    /// <returns>The safe model identifier string.</returns>
    private string? ResolveModelDisplayName()
    {
        var settings = _options.Value;
        if (!string.IsNullOrWhiteSpace(settings.ModelId))
        {
            return settings.ModelId.Trim();
        }

        var path = settings.Embedded?.ModelPath;
        return string.IsNullOrWhiteSpace(path) ? null : Path.GetFileName(path.Trim());
    }

    /// <summary>
    /// Formats a deterministic structured-JSON prompt from the application request.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <returns>The prompt text supplied to LLamaSharp.</returns>
    private static string BuildStructuredPrompt(StructuredGenerationRequest request)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"System: {request.SystemPrompt}");
        sb.AppendLine($"Respond strictly with a valid JSON object matching schema '{request.SchemaName}'.");

        if (request.RequiredJsonProperties is { Count: > 0 })
        {
            sb.Append("Required top-level JSON properties: ");
            sb.AppendLine(string.Join(", ", request.RequiredJsonProperties));
        }

        sb.AppendLine($"User: {request.UserPrompt}");
        sb.Append("Assistant: ");
        return sb.ToString();
    }

    /// <summary>
    /// Determines whether an exception indicates a missing or incompatible native LLamaSharp backend library.
    /// </summary>
    /// <param name="exception">The exception thrown during model loading.</param>
    /// <returns><see langword="true"/> when caused by an unavailable native backend; otherwise <see langword="false"/>.</returns>
    private static bool IsNativeBackendUnavailable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is DllNotFoundException or BadImageFormatException or TypeInitializationException)
            {
                return true;
            }
        }

        return false;
    }
}
