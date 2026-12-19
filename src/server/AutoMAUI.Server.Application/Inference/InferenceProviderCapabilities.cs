namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Describes the operations supported by an inference provider.
/// </summary>
/// <param name="SupportsStructuredJson">Whether the provider supports structured JSON output generation.</param>
/// <param name="SupportsWarmUp">Whether the provider supports explicit warm-up or readiness probing.</param>
/// <param name="SupportsStatusCheck">Whether the provider exposes lifecycle status reporting.</param>
public sealed record InferenceProviderCapabilities(
    bool SupportsStructuredJson,
    bool SupportsWarmUp,
    bool SupportsStatusCheck);
