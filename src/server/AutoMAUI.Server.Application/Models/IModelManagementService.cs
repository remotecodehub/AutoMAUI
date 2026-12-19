namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Application-owned contract for GGUF model discovery, configuration, authenticated download, and availability tracking.
/// </summary>
public interface IModelManagementService
{
    /// <summary>
    /// Returns the current secret-free configuration, availability, and download progress snapshot.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the status query.</param>
    /// <returns>The current <see cref="ModelStatusSnapshot"/>.</returns>
    Task<ModelStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Discovers local <c>.gguf</c> model files in the configured models storage directory.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels directory inspection.</param>
    /// <returns>A list of discovered <see cref="LocalModelFileInfo"/> records.</returns>
    Task<IReadOnlyList<LocalModelFileInfo>> DiscoverLocalModelsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and updates the active model source configuration in memory without exposing credentials.
    /// </summary>
    /// <param name="request">The model configuration request.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A <see cref="ModelOperationResult"/> containing the updated snapshot or validation errors.</returns>
    Task<ModelOperationResult> ConfigureAsync(
        ModelConfigurationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reuses a validated local GGUF file when present, or downloads the configured model from Hugging Face atomically.
    /// </summary>
    /// <param name="request">Optional download overrides and wait behavior.</param>
    /// <param name="cancellationToken">A token that cancels waiting for synchronous downloads.</param>
    /// <returns>A <see cref="ModelOperationResult"/> describing availability, in-progress download, or errors.</returns>
    Task<ModelOperationResult> StartDownloadAsync(
        ModelDownloadRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests cancellation of an in-progress model download, cleaning up any partial temporary artifact.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the cancellation request.</param>
    /// <returns>A <see cref="ModelOperationResult"/> carrying the resulting status snapshot.</returns>
    Task<ModelOperationResult> CancelDownloadAsync(CancellationToken cancellationToken = default);
}
