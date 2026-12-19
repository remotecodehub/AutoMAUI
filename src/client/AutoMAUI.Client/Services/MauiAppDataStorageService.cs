using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client.Services;

/// <summary>
/// Resolves centralized application data paths for native .NET MAUI hosts while respecting desktop hierarchy
/// (<c>.../RemoteCodeHub/AutoMAUI.Client/</c>) and Android/iOS OS sandboxes.
/// </summary>
public sealed class MauiAppDataStorageService : IAppDataStorageService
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
    /// Gets a value indicating that native MAUI hosts support local filesystem storage.
    /// </summary>
    public bool SupportsLocalFileSystem => true;

    /// <summary>
    /// Resolves centralized application data directories using platform-appropriate storage APIs.
    /// </summary>
    /// <returns>The resolved <see cref="AppDataPaths"/>.</returns>
    public AppDataPaths GetPaths()
    {
#if ANDROID || IOS
        return AppDataPathResolver.ResolveMobileSandbox(FileSystem.Current.AppDataDirectory);
#else
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            return AppDataPathResolver.ResolveDesktop(localAppData);
        }

        return AppDataPathResolver.ResolveMobileSandbox(FileSystem.Current.AppDataDirectory);
#endif
    }
}
