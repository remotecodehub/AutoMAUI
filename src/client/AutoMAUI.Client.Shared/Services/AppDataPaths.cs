namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Represents the centralized application-owned data directories resolved for the current host platform.
/// </summary>
/// <param name="SupportsLocalFileSystem">Whether the current host supports native local filesystem storage.</param>
/// <param name="RootDirectory">The root application data directory, or <see langword="null"/> on hosts without local filesystem access.</param>
/// <param name="LogsDirectory">The centralized directory for application log files.</param>
/// <param name="DatabaseDirectory">The centralized directory for local database files.</param>
/// <param name="CacheDirectory">The centralized directory for bounded cache artifacts.</param>
/// <param name="PackagesDirectory">The centralized directory for client-managed tool or extension data.</param>
public sealed record AppDataPaths(
    bool SupportsLocalFileSystem,
    string? RootDirectory,
    string? LogsDirectory,
    string? DatabaseDirectory,
    string? CacheDirectory,
    string? PackagesDirectory)
{
    /// <summary>
    /// Represents a host environment (such as browser WebAssembly) that does not provide a native local filesystem directory.
    /// </summary>
    public static AppDataPaths Unsupported { get; } = new(
        SupportsLocalFileSystem: false,
        RootDirectory: null,
        LogsDirectory: null,
        DatabaseDirectory: null,
        CacheDirectory: null,
        PackagesDirectory: null);
}
