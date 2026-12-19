namespace AutoMAUI.Server.Application.Inference.Ports;

/// <summary>
/// Application-owned abstraction for optional GGUF inference providers.
/// </summary>
public interface IInferenceProvider
{
    /// <summary>
    /// Gets the logical name of the inference provider.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Gets the static capability profile of this provider.
    /// </summary>
    InferenceProviderCapabilities Capabilities { get; }

    /// <summary>
    /// Returns the provider's current lifecycle status without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status query.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs asynchronous, best-effort provider initialization or readiness preparation.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels warm-up.</param>
    /// <returns>The updated <see cref="InferenceProviderStatus"/> after warm-up.</returns>
    Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a structured JSON generation request against the provider.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels generation.</param>
    /// <returns>A <see cref="StructuredGenerationResult"/> containing raw JSON or a safe error.</returns>
    Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default);
}
