namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Service-facing abstraction for resolving declared secrets at runtime.
/// Secret values are never stored in package metadata or serialized automation definitions.
/// </summary>
public interface IServiceSecrets
{
    /// <summary>
    /// Resolves the runtime value of a declared secret by name.
    /// </summary>
    /// <param name="secretName">The declared secret name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved secret value, or <c>null</c> if not configured.</returns>
    Task<string?> ResolveSecretAsync(string secretName, CancellationToken cancellationToken = default);
}

