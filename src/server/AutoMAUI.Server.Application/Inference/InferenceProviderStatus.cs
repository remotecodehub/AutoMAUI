namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Represents a safe, point-in-time snapshot of an inference provider's lifecycle state.
/// </summary>
/// <param name="ProviderName">The logical name of the configured provider.</param>
/// <param name="State">The current lifecycle state.</param>
/// <param name="ModelId">The configured model identifier, if applicable.</param>
/// <param name="Capabilities">The capabilities supported by the provider.</param>
/// <param name="LastTransitionAtUtc">The UTC timestamp of the most recent lifecycle transition.</param>
/// <param name="SafeMessage">An optional safe diagnostic message without sensitive details.</param>
public sealed record InferenceProviderStatus(
    string ProviderName,
    InferenceProviderState State,
    string? ModelId,
    InferenceProviderCapabilities Capabilities,
    DateTimeOffset? LastTransitionAtUtc,
    string? SafeMessage);
