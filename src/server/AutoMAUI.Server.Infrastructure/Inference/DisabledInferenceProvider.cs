using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Inference.Ports;

namespace AutoMAUI.Server.Infrastructure.Inference;

/// <summary>
/// Default no-op inference provider used when GGUF inference is disabled in server configuration.
/// </summary>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
internal sealed class DisabledInferenceProvider(TimeProvider timeProvider) : IInferenceProvider
{
    /// <summary>
    /// Timestamp captured when the disabled provider was initialized.
    /// </summary>
    private readonly DateTimeOffset _initializedAtUtc = timeProvider.GetUtcNow();

    /// <summary>
    /// Gets the logical provider name.
    /// </summary>
    public string ProviderName => "Disabled";

    /// <summary>
    /// Gets the capability profile reporting no inference operations supported.
    /// </summary>
    public InferenceProviderCapabilities Capabilities { get; } = new(
        SupportsStructuredJson: false,
        SupportsWarmUp: false,
        SupportsStatusCheck: true);

    /// <summary>
    /// Returns <see cref="InferenceProviderState.Unavailable"/> without triggering any I/O.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status check.</param>
    /// <returns>An unavailable <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateStatus());
    }

    /// <summary>
    /// Returns <see cref="InferenceProviderState.Unavailable"/> immediately without attempting initialization.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the warm-up request.</param>
    /// <returns>An unavailable <see cref="InferenceProviderStatus"/>.</returns>
    public Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(CreateStatus());
    }

    /// <summary>
    /// Returns an <see cref="InferenceErrorKind.Unavailable"/> failure because inference is disabled.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An unavailable failure result.</returns>
    public Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(StructuredGenerationResult.Failure(
            InferenceErrorKind.Unavailable,
            "Inference provider is disabled by server configuration."));
    }

    /// <summary>
    /// Builds the immutable unavailable status snapshot for this disabled provider.
    /// </summary>
    /// <returns>An <see cref="InferenceProviderStatus"/> instance.</returns>
    private InferenceProviderStatus CreateStatus()
    {
        return new InferenceProviderStatus(
            ProviderName,
            InferenceProviderState.Unavailable,
            ModelId: null,
            Capabilities,
            _initializedAtUtc,
            "Inference provider is disabled by server configuration.");
    }
}
