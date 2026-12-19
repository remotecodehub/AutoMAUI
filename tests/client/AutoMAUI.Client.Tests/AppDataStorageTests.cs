using AutoMAUI.Client.Shared.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies centralized cross-platform application data directory resolution for desktop, mobile sandboxes, and browser WebAssembly.
/// </summary>
public sealed class AppDataStorageTests
{
    /// <summary>
    /// Verifies desktop hosts resolve centralized logs, database, cache, and package directories under <c>RemoteCodeHub/AutoMAUI.Client</c>.
    /// </summary>
    [Fact]
    public void ResolveDesktop_UsesRemoteCodeHubAutoMauiClientHierarchy()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "automaui-test-localappdata");
        var paths = AppDataPathResolver.ResolveDesktop(baseDir);

        Assert.True(paths.SupportsLocalFileSystem);
        var expectedRoot = Path.Combine(baseDir, "RemoteCodeHub", "AutoMAUI.Client");
        Assert.Equal(expectedRoot, paths.RootDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "data"), paths.DatabaseDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "cache"), paths.CacheDirectory);
        Assert.Equal(Path.Combine(expectedRoot, "packages"), paths.PackagesDirectory);
    }

    /// <summary>
    /// Verifies Android/iOS mobile hosts preserve their OS-provisioned sandbox root without appending extra desktop segments.
    /// </summary>
    [Fact]
    public void ResolveMobileSandbox_PreservesPlatformSandboxRoot()
    {
        var sandboxRoot = Path.Combine(Path.GetTempPath(), "mobile-sandbox-root");
        var paths = AppDataPathResolver.ResolveMobileSandbox(sandboxRoot);

        Assert.True(paths.SupportsLocalFileSystem);
        Assert.Equal(sandboxRoot, paths.RootDirectory);
        Assert.Equal(Path.Combine(sandboxRoot, "logs"), paths.LogsDirectory);
        Assert.Equal(Path.Combine(sandboxRoot, "data"), paths.DatabaseDirectory);
    }

    /// <summary>
    /// Verifies WebAssembly reports <see cref="AppDataPaths.Unsupported"/> and never claims native local filesystem support.
    /// </summary>
    [Fact]
    public void UnsupportedPaths_ReportNoLocalFileSystemForBrowserWebAssembly()
    {
        var paths = AppDataPaths.Unsupported;

        Assert.False(paths.SupportsLocalFileSystem);
        Assert.Null(paths.RootDirectory);
        Assert.Null(paths.LogsDirectory);
        Assert.Null(paths.DatabaseDirectory);
        Assert.Null(paths.CacheDirectory);
        Assert.Null(paths.PackagesDirectory);
    }
}
