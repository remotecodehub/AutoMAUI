using AutoPackages.Abstractions.Context;
using AutoSerialization.Secrets;

namespace AutoSerialization.Context;

/// <summary>
/// Runtime execution context implementing <see cref="IServiceExecutionContext"/>.
/// Wires execution metadata, variables, secrets, assets, logging, and workspace path safety.
/// </summary>
public sealed class AutomationExecutionContext : IServiceExecutionContext
{
    private readonly string _workspaceRoot;

    public CancellationToken CancellationToken { get; }
    public IServiceExecutionMetadata Metadata { get; }
    public IServiceLogger Logger { get; }
    public IServiceVariables Variables { get; }
    public IServiceSecrets Secrets { get; }
    public IServiceAssets Assets { get; }

    public AutomationExecutionContext(
        string workspaceRoot,
        IServiceVariables variables,
        IServiceSecrets secrets,
        IServiceExecutionMetadata? metadata = null,
        IServiceLogger? logger = null,
        IServiceAssets? assets = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot))
        {
            throw new ArgumentException("Workspace root cannot be empty.", nameof(workspaceRoot));
        }

        _workspaceRoot = System.IO.Path.GetFullPath(workspaceRoot);
        Variables = variables ?? throw new ArgumentNullException(nameof(variables));
        Secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        CancellationToken = cancellationToken;

        Metadata = metadata ?? new SimpleExecutionMetadata();
        Logger = logger ?? new NullServiceLogger();
        Assets = assets ?? new NullServiceAssets();
    }

    /// <summary>
    /// Resolves a safe, package-relative workspace path.
    /// Rejects directory traversal and paths escaping the automation workspace root.
    /// </summary>
    public string ResolveWorkspacePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("Relative path cannot be empty.", nameof(relativePath));
        }

        if (!PackagePathHelper.ValidateAndNormalizePath(relativePath, out var normalized, out var diagnostics) || normalized == null)
        {
            string msg = diagnostics.Count > 0 ? diagnostics[0].Message : "Invalid relative path.";
            throw new UnauthorizedAccessException($"Invalid or escaping workspace path '{relativePath}': {msg}");
        }

        string fullPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(_workspaceRoot, normalized));
        if (!fullPath.StartsWith(_workspaceRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException($"Path '{relativePath}' escapes workspace root.");
        }

        return fullPath;
    }
}

/// <summary>
/// Default execution metadata implementation.
/// </summary>
public sealed class SimpleExecutionMetadata : IServiceExecutionMetadata
{
    public string ExecutionId { get; init; } = Guid.NewGuid().ToString("N");
    public string NodeId { get; init; } = "root";
    public string AutomationId { get; init; } = "default";
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Null-object implementation of <see cref="IServiceLogger"/>.
/// </summary>
public sealed class NullServiceLogger : IServiceLogger
{
    public static readonly NullServiceLogger Instance = new();
    public void LogDebug(string message) { }
    public void LogInfo(string message) { }
    public void LogWarning(string message) { }
    public void LogError(string message, Exception? exception = null) { }
}

/// <summary>
/// Null-object implementation of <see cref="IServiceAssets"/>.
/// </summary>
public sealed class NullServiceAssets : IServiceAssets
{
    public static readonly NullServiceAssets Instance = new();
    public Stream OpenAssetStream(string relativePath) => throw new FileNotFoundException($"Asset not found: {relativePath}");
    public bool AssetExists(string relativePath) => false;
}
