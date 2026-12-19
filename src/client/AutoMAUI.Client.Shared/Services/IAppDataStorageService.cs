namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Provides centralized, platform-appropriate application data directory resolution for AutoMAUI clients.
/// </summary>
public interface IAppDataStorageService
{
    /// <summary>
    /// Gets the canonical company/publisher segment (<c>RemoteCodeHub</c>).
    /// </summary>
    string CompanyName { get; }

    /// <summary>
    /// Gets the canonical product segment (<c>AutoMAUI.Client</c>).
    /// </summary>
    string ProductName { get; }

    /// <summary>
    /// Gets a value indicating whether the active host supports local filesystem storage.
    /// </summary>
    bool SupportsLocalFileSystem { get; }

    /// <summary>
    /// Resolves the centralized application data directory layout for the current host.
    /// </summary>
    /// <returns>The resolved <see cref="AppDataPaths"/>.</returns>
    AppDataPaths GetPaths();
}
