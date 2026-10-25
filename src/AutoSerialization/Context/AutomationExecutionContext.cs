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

    /// <summary>
    /// Gets the service-facing logger. Always a <see cref="MaskingServiceLogger"/> bound to
    /// <see cref="SecretMasker"/>, so secrets resolved during the run are redacted automatically
    /// before messages reach the host-supplied logger.
    /// </summary>
    public IServiceLogger Logger { get; }
    public IServiceVariables Variables { get; }
    public IServiceSecrets Secrets { get; }
    public IServiceAssets Assets { get; }

    /// <summary>
    /// Gets the masker used to protect <see cref="Logger"/>. When <see cref="Secrets"/> is an
    /// <see cref="AutomationSecretStore"/>, this is the store's masker, so every secret it resolves
    /// is redacted from context logging.
    /// </summary>
    public ISecretMasker SecretMasker { get; }

    /// <param name="workspaceRoot">Automation workspace root directory.</param>
    /// <param name="variables">Runtime variable store.</param>
    /// <param name="secrets">Runtime secret store.</param>
    /// <param name="metadata">Optional execution metadata.</param>
    /// <param name="logger">Optional host logger; it is automatically wrapped with secret masking.</param>
    /// <param name="assets">Optional asset accessor.</param>
    /// <param name="cancellationToken">Run cancellation token.</param>
    /// <param name="secretMasker">
    /// Optional masker. Defaults to the masker of <paramref name="secrets"/> when it is an
    /// <see cref="AutomationSecretStore"/>; otherwise a new <see cref="AutoSerialization.Secrets.SecretMasker"/>.
    /// When supplied together with an <see cref="AutomationSecretStore"/>, it must be the store's masker.
    /// </param>
    public AutomationExecutionContext(
        string workspaceRoot,
        IServiceVariables variables,
        IServiceSecrets secrets,
        IServiceExecutionMetadata? metadata = null,
        IServiceLogger? logger = null,
        IServiceAssets? assets = null,
        CancellationToken cancellationToken = default,
        ISecretMasker? secretMasker = null)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot))
        {
            throw new ArgumentException("Workspace root cannot be empty.", nameof(workspaceRoot));
        }

        _workspaceRoot = System.IO.Path.GetFullPath(workspaceRoot);
        Variables = variables ?? throw new ArgumentNullException(nameof(variables));
        Secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        CancellationToken = cancellationToken;

        ISecretMasker? storeMasker = (secrets as AutomationSecretStore)?.Masker;
        if (secretMasker != null && storeMasker != null && !ReferenceEquals(secretMasker, storeMasker))
        {
            // A different masker would never learn the secrets resolved by the store, silently
            // disabling redaction of context log messages.
            throw new ArgumentException(
                "The supplied secret masker must be the same instance used by the AutomationSecretStore.",
                nameof(secretMasker));
        }

        SecretMasker = secretMasker ?? storeMasker ?? new AutoSerialization.Secrets.SecretMasker();

        Metadata = metadata ?? new SimpleExecutionMetadata();
        Logger = MaskingServiceLogger.Wrap(logger ?? NullServiceLogger.Instance, SecretMasker);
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
