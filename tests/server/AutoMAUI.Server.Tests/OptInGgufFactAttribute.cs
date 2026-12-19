using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Marks an xUnit test as an opt-in real GGUF integration test that executes only when explicit environment prerequisites are satisfied.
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
    /// Environment variable optionally overriding the GGUF context size in tokens.
    /// </summary>
    public const string ContextSizeEnvVar = "AUTOMAI_GGUF_CONTEXT_SIZE";

    /// <summary>
    /// Environment variable optionally overriding the number of GPU layers to offload.
    /// </summary>
    public const string GpuLayerCountEnvVar = "AUTOMAI_GGUF_GPU_LAYER_COUNT";

    /// <summary>
    /// Initializes a new instance of the <see cref="OptInGgufFactAttribute"/> class and evaluates opt-in prerequisites.
    /// </summary>
    public OptInGgufFactAttribute()
    {
        var enabled = Environment.GetEnvironmentVariable(EnabledEnvVar);
        if (!string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(enabled, "1", StringComparison.Ordinal))
        {
            Skip = $"Opt-in GGUF test skipped: set {EnabledEnvVar}=true and {ModelPathEnvVar}=<path-to-model.gguf> to run.";
            return;
        }

        var modelPath = Environment.GetEnvironmentVariable(ModelPathEnvVar);
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            Skip = $"Opt-in GGUF test skipped: {ModelPathEnvVar} is not set.";
            return;
        }

        if (!File.Exists(modelPath))
        {
            Skip = $"Opt-in GGUF test skipped: model file specified by {ModelPathEnvVar} does not exist.";
        }
    }
}
