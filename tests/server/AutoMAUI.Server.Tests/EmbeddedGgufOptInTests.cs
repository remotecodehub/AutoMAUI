using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Inference;
using AutoMAUI.Server.Infrastructure.Inference;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using Xunit.Abstractions;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Isolated opt-in real-model GGUF integration tests separated by backend (<c>Cpu</c>, <c>Cuda12</c>, and <c>Vulkan</c>).
/// Each backend must be executed in its own process via <c>AUTOMAI_GGUF_BACKEND</c>.
/// </summary>
/// <param name="output">xUnit diagnostic output writer.</param>
public sealed class EmbeddedGgufOptInTests(ITestOutputHelper output)
{
    /// <summary>
    /// Shared JSON options matching the server's camelCase and string-enum configuration.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    /// <summary>
    /// Validates real GGUF CPU baseline: lifecycle, structured JSON generation, schema validation, repeated inference, cancellation, timeout, and disposal.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact(EmbeddedGgufOptions.CpuBackend)]
    [Trait("Category", "RealGguf-Cpu")]
    public async Task CpuBaseline_LifecycleStructuredGenerationRepeatedCancellationAndDisposal_Succeed()
    {
        var options = BuildOptionsFromEnvironment(
            EmbeddedGgufOptions.CpuBackend,
            defaultGpuLayers: 0,
            defaultThreads: 6,
            defaultMainGpu: 0,
            maxTokens: 512);

        await RunFullLifecycleValidationAsync(options, expectedNativeSubstring: "Avx");
    }

    /// <summary>
    /// Validates HTTP status and warm-up endpoints on the CPU baseline backend with a real GGUF model.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact(EmbeddedGgufOptions.CpuBackend)]
    [Trait("Category", "RealGguf-Cpu")]
    public async Task CpuBaseline_HttpStatusAndWarmUpEndpoints_TransitionToReady()
    {
        var options = BuildOptionsFromEnvironment(
            EmbeddedGgufOptions.CpuBackend,
            defaultGpuLayers: 0,
            defaultThreads: 6,
            defaultMainGpu: 0,
            maxTokens: 64);

        await RunHttpWarmUpValidationAsync(options);
    }

    /// <summary>
    /// Validates real GGUF execution on NVIDIA RTX 3060 via CUDA 12 with explicit GPU layer offloading and no silent CPU fallback.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact(EmbeddedGgufOptions.Cuda12Backend)]
    [Trait("Category", "RealGguf-Cuda12")]
    public async Task Cuda12_NvidiaGpuOffloadLifecycleAndInference_Succeed()
    {
        var options = BuildOptionsFromEnvironment(
            EmbeddedGgufOptions.Cuda12Backend,
            defaultGpuLayers: 20,
            defaultThreads: 6,
            defaultMainGpu: 0,
            maxTokens: 512);

        await RunFullLifecycleValidationAsync(options, expectedNativeSubstring: "Cuda");
    }

    /// <summary>
    /// Validates real GGUF execution on AMD Radeon RX 550 via Vulkan with explicit device selection and GPU layer offloading.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [OptInGgufFact(EmbeddedGgufOptions.VulkanBackend)]
    [Trait("Category", "RealGguf-Vulkan")]
    public async Task Vulkan_AmdGpuOffloadLifecycleAndInference_Succeed()
    {
        var options = BuildOptionsFromEnvironment(
            EmbeddedGgufOptions.VulkanBackend,
            defaultGpuLayers: 10,
            defaultThreads: 6,
            defaultMainGpu: 1,
            maxTokens: 128);

        await RunFullLifecycleValidationAsync(options, expectedNativeSubstring: "Vulkan");
    }

    /// <summary>
    /// Executes the complete real-model lifecycle, structured generation, repeated inference, cancellation, and unload validation for a backend.
    /// </summary>
    /// <param name="options">Configured inference options.</param>
    /// <param name="expectedNativeSubstring">Expected substring in the resolved LLamaSharp native library type name.</param>
    /// <returns>A task representing the asynchronous validation.</returns>
    private async Task RunFullLifecycleValidationAsync(InferenceOptions options, string expectedNativeSubstring)
    {
        await using var provider = new EmbeddedLlamaSharpInferenceProvider(
            Options.Create(options),
            TimeProvider.System,
            NullLogger<EmbeddedLlamaSharpInferenceProvider>.Instance);
        using var service = new InferenceService(provider, options, TimeProvider.System);

        var before = await service.GetStatusAsync();
        Assert.Equal(InferenceProviderState.Stopped, before.State);

        if (string.Equals(options.Embedded.Backend, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine($"[nvidia-smi BEFORE load] {TryQueryNvidiaSmi()}");
        }

        var initStopwatch = Stopwatch.StartNew();
        var warmed = await service.WarmUpAsync();
        initStopwatch.Stop();

        if (string.Equals(options.Embedded.Backend, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine($"[nvidia-smi AFTER load] {TryQueryNvidiaSmi()}");
        }

        output.WriteLine($"Backend={options.Embedded.Backend}, Native={provider.ResolvedNativeBackendType}, Fallback={provider.UsedCpuFallback}");
        output.WriteLine($"AvailableDevices=[{string.Join(" | ", provider.AvailableDevices)}]");
        output.WriteLine($"WarmUpState={warmed.State}, Message={warmed.SafeMessage}, InitMs={initStopwatch.ElapsedMilliseconds}");
        output.WriteLine($"Config: Context={options.Embedded.ContextSize}, GpuLayers={options.Embedded.GpuLayerCount}, MainGpu={options.Embedded.MainGpu}, Threads={options.Embedded.Threads}, MaxTokens={options.Embedded.MaxTokens}");

        foreach (var line in EmbeddedLlamaSharpInferenceProvider.NativeDiagnostics)
        {
            output.WriteLine($"[llama.cpp] {line}");
        }

        Assert.Equal(InferenceProviderState.Ready, warmed.State);
        Assert.False(provider.UsedCpuFallback);
        Assert.NotNull(provider.ResolvedNativeBackendType);
        Assert.Contains(expectedNativeSubstring, provider.ResolvedNativeBackendType, StringComparison.OrdinalIgnoreCase);

        var idempotent = await service.WarmUpAsync();
        Assert.Equal(InferenceProviderState.Ready, idempotent.State);

        var request = new StructuredGenerationRequest(
            "You are a concise JSON generator. Return a valid JSON object containing 'status' and 'summary' string fields.",
            "Return {\"status\":\"ok\",\"summary\":\"validation passed\"}.",
            "validation_schema",
            RequiredJsonProperties: ["status", "summary"]);

        var infer1Watch = Stopwatch.StartNew();
        var first = await service.GenerateStructuredAsync(request);
        infer1Watch.Stop();
        output.WriteLine($"Inference #1: Success={first.IsSuccess}, ElapsedMs={infer1Watch.ElapsedMilliseconds}, Output={first.RawJson}, Error={first.SafeErrorMessage}");
        Assert.True(first.IsSuccess, first.SafeErrorMessage);

        using (var doc = JsonDocument.Parse(first.RawJson!))
        {
            Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
            Assert.True(doc.RootElement.TryGetProperty("status", out _));
            Assert.True(doc.RootElement.TryGetProperty("summary", out _));
        }

        var infer2Watch = Stopwatch.StartNew();
        var second = await service.GenerateStructuredAsync(request);
        infer2Watch.Stop();
        output.WriteLine($"Inference #2: Success={second.IsSuccess}, ElapsedMs={infer2Watch.ElapsedMilliseconds}, Output={second.RawJson}, Error={second.SafeErrorMessage}");
        Assert.True(second.IsSuccess, second.SafeErrorMessage);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var canceled = await service.GenerateStructuredAsync(request, cts.Token);
        Assert.False(canceled.IsSuccess);
        Assert.Equal(InferenceErrorKind.Canceled, canceled.ErrorKind);

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1));
        await Task.Delay(15);
        var timedOut = await service.GenerateStructuredAsync(request, timeoutCts.Token);
        Assert.False(timedOut.IsSuccess);
        Assert.True(
            timedOut.ErrorKind is InferenceErrorKind.Canceled or InferenceErrorKind.Timeout,
            $"Expected Canceled or Timeout, got {timedOut.ErrorKind}.");

        var unloaded = await provider.UnloadAsync();
        Assert.Equal(InferenceProviderState.Stopped, unloaded.State);

        if (string.Equals(options.Embedded.Backend, EmbeddedGgufOptions.Cuda12Backend, StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine($"[nvidia-smi AFTER unload] {TryQueryNvidiaSmi()}");
        }
    }

    /// <summary>
    /// Queries <c>nvidia-smi</c> for GPU name and VRAM usage when available on the host.
    /// </summary>
    /// <returns>The trimmed CSV output or a diagnostic message if unavailable.</returns>
    private static string TryQueryNvidiaSmi()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=index,name,memory.total,memory.used,memory.free --format=csv,noheader",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process is null)
            {
                return "nvidia-smi unavailable";
            }

            var text = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(5000);
            return string.IsNullOrWhiteSpace(text) ? "no output" : text;
        }
        catch (Exception ex)
        {
            return $"nvidia-smi error: {ex.Message}";
        }
    }

    /// <summary>
    /// Validates HTTP <c>/api/inference/status</c> and <c>/api/inference/warmup</c> against the real embedded model.
    /// </summary>
    /// <param name="options">Configured inference options.</param>
    /// <returns>A task representing the asynchronous validation.</returns>
    private async Task RunHttpWarmUpValidationAsync(InferenceOptions options)
    {
        await using var factory = new TestServerFactory("Production", new Dictionary<string, string?>
        {
            ["Inference:Provider"] = InferenceOptions.EmbeddedLlamaSharpProvider,
            ["Inference:Embedded:Backend"] = options.Embedded.Backend,
            ["Inference:Embedded:ModelPath"] = options.Embedded.ModelPath,
            ["Inference:Embedded:ContextSize"] = options.Embedded.ContextSize.ToString(),
            ["Inference:Embedded:GpuLayerCount"] = options.Embedded.GpuLayerCount.ToString(),
            ["Inference:Embedded:Threads"] = options.Embedded.Threads?.ToString(),
            ["Inference:Embedded:MainGpu"] = options.Embedded.MainGpu?.ToString(),
            ["Inference:Embedded:MaxTokens"] = options.Embedded.MaxTokens.ToString()
        });
        using var client = factory.CreateClient();

        var initial = await client.GetFromJsonAsync<InferenceStatusResponse>("/api/inference/status", JsonOptions);
        Assert.NotNull(initial);
        Assert.Equal(InferenceProviderState.Stopped, initial.State);

        using var warmUpResponse = await client.PostAsync("/api/inference/warmup", content: null);
        Assert.Equal(HttpStatusCode.OK, warmUpResponse.StatusCode);

        var ready = await warmUpResponse.Content.ReadFromJsonAsync<InferenceStatusResponse>(JsonOptions);
        Assert.NotNull(ready);
        Assert.Equal(InferenceProviderState.Ready, ready.State);
        output.WriteLine($"HTTP WarmUp: State={ready.State}, Message={ready.Message}");
        foreach (var line in EmbeddedLlamaSharpInferenceProvider.NativeDiagnostics)
        {
            output.WriteLine($"[llama.cpp] {line}");
        }
    }

    /// <summary>
    /// Builds <see cref="InferenceOptions"/> from environment variables with backend-specific defaults.
    /// </summary>
    /// <param name="backend">The target backend name.</param>
    /// <param name="defaultGpuLayers">Default GPU layer count when not overridden by environment.</param>
    /// <param name="defaultThreads">Default CPU thread count.</param>
    /// <param name="defaultMainGpu">Default GPU device index.</param>
    /// <param name="maxTokens">Maximum tokens to generate.</param>
    /// <returns>Configured <see cref="InferenceOptions"/>.</returns>
    private static InferenceOptions BuildOptionsFromEnvironment(
        string backend,
        int defaultGpuLayers,
        int defaultThreads,
        int defaultMainGpu,
        int maxTokens)
    {
        var modelPath = Environment.GetEnvironmentVariable(OptInGgufFactAttribute.ModelPathEnvVar)!;
        var contextSize = uint.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.ContextSizeEnvVar),
            out var parsedContext)
            ? parsedContext
            : 4096u;
        var gpuLayerCount = int.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.GpuLayerCountEnvVar),
            out var parsedGpuLayers)
            ? parsedGpuLayers
            : defaultGpuLayers;
        var threads = int.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.ThreadsEnvVar),
            out var parsedThreads)
            ? parsedThreads
            : defaultThreads;
        var mainGpu = int.TryParse(
            Environment.GetEnvironmentVariable(OptInGgufFactAttribute.MainGpuEnvVar),
            out var parsedMainGpu)
            ? parsedMainGpu
            : defaultMainGpu;

        return new InferenceOptions
        {
            Provider = InferenceOptions.EmbeddedLlamaSharpProvider,
            RequestTimeoutSeconds = 120,
            WarmUpTimeoutSeconds = 120,
            Embedded = new EmbeddedGgufOptions
            {
                Backend = backend,
                AllowCpuFallback = false,
                ModelPath = modelPath,
                ContextSize = contextSize,
                GpuLayerCount = gpuLayerCount,
                Threads = threads,
                MainGpu = mainGpu,
                MaxTokens = maxTokens,
                Temperature = 0.0f,
                UseJsonGrammar = true
            }
        };
    }

    /// <summary>
    /// Creates serializer options with web defaults and string enum conversion.
    /// </summary>
    /// <returns>The configured <see cref="JsonSerializerOptions"/> instance.</returns>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
