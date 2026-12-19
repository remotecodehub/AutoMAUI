using LLama.Abstractions;
using LLama.Native;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Explicit LLamaSharp native library selecting policy that targets CUDA 12 (<c>cuda12</c>)
/// even on hosts where CUDA 13 is installed side-by-side.
/// </summary>
internal sealed class Cuda12NativeLibrarySelectingPolicy : INativeLibrarySelectingPolicy
{
    /// <summary>
    /// Fallback default selecting policy used only when <see cref="NativeLibraryConfig.Description.AllowFallback"/> is enabled.
    /// </summary>
    private readonly DefaultNativeLibrarySelectingPolicy _fallbackPolicy = new();

    /// <summary>
    /// Selects the CUDA 12 native library first and optionally yields CPU fallback candidates when allowed.
    /// </summary>
    /// <param name="description">The native library configuration description.</param>
    /// <param name="systemInfo">Detected host system information.</param>
    /// <param name="logCallback">Optional native loader log callback.</param>
    /// <returns>An ordered sequence of native library candidates to probe.</returns>
    public IEnumerable<INativeLibrary> Apply(
        NativeLibraryConfig.Description description,
        SystemInfo systemInfo,
        NativeLogConfig.LLamaLogCallback? logCallback = null)
    {
        yield return new NativeLibraryWithCuda(
            12,
            description.Library,
            description.AvxLevel,
            description.SkipCheck);

        if (!description.AllowFallback)
        {
            yield break;
        }

        var cpuDescription = new NativeLibraryConfig.Description(
            description.Path,
            description.Library,
            false,
            false,
            description.AvxLevel,
            true,
            description.SkipCheck,
            description.SearchDirectories);

        foreach (var candidate in _fallbackPolicy.Apply(cpuDescription, systemInfo, logCallback))
        {
            yield return candidate;
        }
    }
}
