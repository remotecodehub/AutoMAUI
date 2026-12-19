using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Marks an xUnit test as an opt-in real GGUF integration test that executes only when explicit environment prerequisites and backend selection match.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class OptInGgufFactAttribute : FactAttribute
{
    /// <summary>
    /// Environment variable enabling real local GGUF integration tests (<c>true</c> or <c>1</c>).
    /// </summary>
    public const string EnabledEnvVar = "AUTOMAI_GGUF_TESTS_ENABLED";

    /// <summary>
    /// Environment variable specifying the local GGUF model file path.
    /// </summary>
    public const string ModelPathEnvVar = "AUTOMAI_GGUF_MODEL_PATH";

    /// <summary>
    /// Environment variable selecting the target native backend (<c>Cpu</c>, <c>Cuda12</c>, or <c>Vulkan</c>).
    /// </summary>
    public const string BackendEnvVar = "AUTOMAI_GGUF_BACKEND";

    /// <summary>
    /// Environment variable optionally overriding the GGUF context size in tokens.
    /// </summary>
    public const string ContextSizeEnvVar = "AUTOMAI_GGUF_CONTEXT_SIZE";

    /// <summary>
    /// Environment variable optionally overriding the number of GPU layers to offload.
    /// </summary>
    public const string GpuLayerCountEnvVar = "AUTOMAI_GGUF_GPU_LAYER_COUNT";

    /// <summary>
    /// Environment variable optionally overriding CPU thread count.
    /// </summary>
    public const string ThreadsEnvVar = "AUTOMAI_GGUF_THREADS";

    /// <summary>
    /// Environment variable optionally selecting the main GPU device index.
    /// </summary>
    public const string MainGpuEnvVar = "AUTOMAI_GGUF_MAIN_GPU";

    /// <summary>
    /// Initializes a new instance of the <see cref="OptInGgufFactAttribute"/> class and evaluates opt-in prerequisites for the required backend.
    /// </summary>
    /// <param name="requiredBackend">The required backend name (<c>Cpu</c>, <c>Cuda12</c>, or <c>Vulkan</c>).</param>
    public OptInGgufFactAttribute(string requiredBackend)
    {
        var enabled = Environment.GetEnvironmentVariable(EnabledEnvVar);
        if (!string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(enabled, "1", StringComparison.Ordinal))
        {
            Skip = $"Opt-in GGUF ({requiredBackend}) test skipped: set {EnabledEnvVar}=true, {BackendEnvVar}={requiredBackend}, and {ModelPathEnvVar}=<path-to-model.gguf>.";
            return;
        }

        var selectedBackend = Environment.GetEnvironmentVariable(BackendEnvVar) ?? "Cpu";
        if (!string.Equals(selectedBackend.Trim(), requiredBackend, StringComparison.OrdinalIgnoreCase))
        {
            Skip = $"Opt-in GGUF ({requiredBackend}) test skipped: {BackendEnvVar} is '{selectedBackend}', not '{requiredBackend}'.";
            return;
        }

        var modelPath = Environment.GetEnvironmentVariable(ModelPathEnvVar);
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            Skip = $"Opt-in GGUF ({requiredBackend}) test skipped: {ModelPathEnvVar} is not set.";
            return;
        }

        if (!File.Exists(modelPath))
        {
            Skip = $"Opt-in GGUF ({requiredBackend}) test skipped: model file specified by {ModelPathEnvVar} does not exist.";
        }
    }
}
