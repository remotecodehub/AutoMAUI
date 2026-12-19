namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Pure cross-platform helper resolving centralized application data directories without hard-coding OS-specific paths.
/// </summary>
public static class AppDataPathResolver
{
    /// <summary>
    /// Canonical company/publisher directory segment.
    /// </summary>
    public const string DefaultCompanyName = "RemoteCodeHub";

    /// <summary>
    /// Canonical product directory segment.
    /// </summary>
    public const string DefaultProductName = "AutoMAUI.Client";

    /// <summary>
    /// Resolves centralized desktop paths under <c>&lt;baseLocalAppData&gt;/RemoteCodeHub/AutoMAUI.Client/</c>.
    /// </summary>
    /// <param name="baseLocalAppDataDirectory">The platform-supplied local application data base directory.</param>
    /// <returns>The resolved <see cref="AppDataPaths"/> hierarchy.</returns>
    public static AppDataPaths ResolveDesktop(string baseLocalAppDataDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseLocalAppDataDirectory))
        {
            throw new ArgumentException("Base local application data directory is required.", nameof(baseLocalAppDataDirectory));
        }

        var root = Path.Combine(baseLocalAppDataDirectory.Trim(), DefaultCompanyName, DefaultProductName);
        return BuildFromRoot(root);
    }

    /// <summary>
    /// Resolves centralized mobile sandbox paths directly inside the OS-provisioned sandbox root (Android/iOS).
    /// </summary>
    /// <param name="sandboxAppDataDirectory">The OS-provisioned sandbox application data directory.</param>
    /// <returns>The resolved <see cref="AppDataPaths"/> hierarchy inside the sandbox.</returns>
    public static AppDataPaths ResolveMobileSandbox(string sandboxAppDataDirectory)
    {
        if (string.IsNullOrWhiteSpace(sandboxAppDataDirectory))
        {
            throw new ArgumentException("Sandbox application data directory is required.", nameof(sandboxAppDataDirectory));
        }

        return BuildFromRoot(sandboxAppDataDirectory.Trim());
    }

    /// <summary>
    /// Builds standard child subdirectories (<c>logs</c>, <c>data</c>, <c>cache</c>, <c>packages</c>) under <paramref name="root"/>.
    /// </summary>
    /// <param name="root">The resolved root directory.</param>
    /// <returns>The constructed <see cref="AppDataPaths"/>.</returns>
    private static AppDataPaths BuildFromRoot(string root)
    {
        return new AppDataPaths(
            SupportsLocalFileSystem: true,
            RootDirectory: root,
            LogsDirectory: Path.Combine(root, "logs"),
            DatabaseDirectory: Path.Combine(root, "data"),
            CacheDirectory: Path.Combine(root, "cache"),
            PackagesDirectory: Path.Combine(root, "packages"));
    }
}
