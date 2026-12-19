namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Orchestrates one-time non-blocking startup warm-up, on-demand status checks,
/// and user-initiated warm-up retries for the configured inference provider.
/// </summary>
public interface IInferenceReadinessService
{
    /// <summary>
    /// Occurs whenever <see cref="CurrentSnapshot"/> changes.
    /// </summary>
    event Action? Changed;

    /// <summary>
    /// Gets the latest known inference readiness snapshot.
    /// </summary>
    InferenceReadinessSnapshot CurrentSnapshot { get; }

    /// <summary>
    /// Dispatches a single best-effort, non-blocking inference warm-up request during application startup.
    /// Repeated invocations (such as resume or secondary window events) are ignored safely.
    /// </summary>
    void StartBackgroundWarmUp();

    /// <summary>
    /// Queries <c>GET /api/inference/status</c> on demand without triggering model loading.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status check.</param>
    /// <returns>The updated <see cref="InferenceReadinessSnapshot"/>.</returns>
    Task<InferenceReadinessSnapshot> RefreshStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests a user-initiated best-effort warm-up via <c>POST /api/inference/warmup?wait=false</c>.
    /// Concurrent duplicate requests are coalesced/prevented.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The updated <see cref="InferenceReadinessSnapshot"/>.</returns>
    Task<InferenceReadinessSnapshot> RequestWarmUpAsync(CancellationToken cancellationToken = default);
}
