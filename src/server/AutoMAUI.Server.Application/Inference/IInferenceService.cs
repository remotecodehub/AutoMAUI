namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Application-level facade enforcing lifecycle idempotency, concurrency limits, timeouts, and output validation around <see cref="Ports.IInferenceProvider"/>.
/// </summary>
public interface IInferenceService
{
    /// <summary>
    /// Retrieves the current inference provider status without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The current <see cref="InferenceProviderStatus"/>.</returns>
    Task<InferenceProviderStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests asynchronous, idempotent warm-up of the configured inference provider and awaits completion.
    /// Concurrent requests share a single in-flight warm-up operation without triggering duplicate loads.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels waiting for warm-up.</param>
    /// <returns>The resulting <see cref="InferenceProviderStatus"/>.</returns>
    Task<InferenceProviderStatus> WarmUpAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Initiates asynchronous, idempotent, best-effort warm-up and returns promptly with an in-progress or current status snapshot
    /// without blocking caller startup.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the initial status check.</param>
    /// <returns>The prompt <see cref="InferenceProviderStatus"/> snapshot.</returns>
    Task<InferenceProviderStatus> StartWarmUpAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates request bounds, enforces concurrency and timeout limits, invokes the provider, and validates structured JSON output.
    /// </summary>
    /// <param name="request">The structured generation request.</param>
    /// <param name="cancellationToken">A token that cancels the generation request.</param>
    /// <returns>A validated <see cref="StructuredGenerationResult"/>.</returns>
    Task<StructuredGenerationResult> GenerateStructuredAsync(
        StructuredGenerationRequest request,
        CancellationToken cancellationToken = default);
}
