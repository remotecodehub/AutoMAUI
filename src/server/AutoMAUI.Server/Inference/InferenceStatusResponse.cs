using AutoMAUI.Server.Application.Inference;

namespace AutoMAUI.Server.Inference;

/// <summary>
/// HTTP response payload describing the current lifecycle status and capabilities of the configured inference provider.
/// </summary>
/// <param name="ProviderName">The logical name of the configured provider.</param>
/// <param name="State">The current provider lifecycle state.</param>
/// <param name="ModelId">The configured model identifier, if applicable.</param>
/// <param name="SupportsStructuredJson">Whether structured JSON generation is supported.</param>
/// <param name="SupportsWarmUp">Whether provider warm-up is supported.</param>
/// <param name="SupportsStatusCheck">Whether status reporting is supported.</param>
/// <param name="LastTransitionAtUtc">The UTC timestamp of the last lifecycle transition.</param>
/// <param name="Message">An optional safe diagnostic message.</param>
public sealed record InferenceStatusResponse(
    string ProviderName,
    InferenceProviderState State,
    string? ModelId,
    bool SupportsStructuredJson,
    bool SupportsWarmUp,
    bool SupportsStatusCheck,
    DateTimeOffset? LastTransitionAtUtc,
    string? Message);
