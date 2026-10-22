namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Service-facing execution context supplied by the AutoSharp runtime to plugin action methods.
/// Concrete implementations are runtime-owned and injected by AutoSharp.
/// Plugins must not depend on concrete runtime context types.
/// </summary>
public interface IServiceExecutionContext
{
    /// <summary>
    /// Gets the cancellation token for the current execution step or automation run.
    /// </summary>
    CancellationToken CancellationToken { get; }

    /// <summary>
    /// Gets execution metadata for the current node and automation.
    /// </summary>
    IServiceExecutionMetadata Metadata { get; }

    /// <summary>
    /// Gets the structured logger for the executing action.
    /// </summary>
    IServiceLogger Logger { get; }

    /// <summary>
    /// Gets the variable accessor for reading and propagating execution values.
    /// </summary>
    IServiceVariables Variables { get; }

    /// <summary>
    /// Gets the secret resolver abstraction for securely retrieving declared secrets.
    /// </summary>
    IServiceSecrets Secrets { get; }

    /// <summary>
    /// Gets the asset provider abstraction for opening packaged static resources.
    /// </summary>
    IServiceAssets Assets { get; }

    /// <summary>
    /// Resolves a safe, package-relative workspace path.
    /// Rejects directory traversal and paths escaping the automation workspace root.
    /// </summary>
    /// <param name="relativePath">A relative path inside the workspace.</param>
    /// <returns>The resolved absolute path within the workspace.</returns>
    string ResolveWorkspacePath(string relativePath);
}

