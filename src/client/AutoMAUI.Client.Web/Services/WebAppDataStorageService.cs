using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client.Web.Services;

/// <summary>
/// WebAssembly implementation of <see cref="IAppDataStorageService"/> explicitly reporting that
/// browser-hosted WebAssembly does not provide a native local filesystem directory.
/// </summary>
public sealed class WebAppDataStorageService : IAppDataStorageService
{
    /// <summary>
    /// Gets the canonical company/publisher segment (<c>RemoteCodeHub</c>).
    /// </summary>
    public string CompanyName => AppDataPathResolver.DefaultCompanyName;

    /// <summary>
    /// Gets the canonical product segment (<c>AutoMAUI.Client</c>).
    /// </summary>
    public string ProductName => AppDataPathResolver.DefaultProductName;

    /// <summary>
    /// Gets a value indicating that browser WebAssembly does not support native local filesystem storage.
    /// </summary>
    public bool SupportsLocalFileSystem => false;

    /// <summary>
    /// Returns <see cref="AppDataPaths.Unsupported"/> for browser WebAssembly.
    /// </summary>
    /// <returns><see cref="AppDataPaths.Unsupported"/>.</returns>
    public AppDataPaths GetPaths() => AppDataPaths.Unsupported;
}
