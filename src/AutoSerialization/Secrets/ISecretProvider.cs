namespace AutoSerialization.Secrets;

/// <summary>
/// Provider-independent contract representing runtime secret resolution.
/// Concrete adapters (such as HashiCorp Vault) implement this interface.
/// </summary>
public interface ISecretProvider
{
    /// <summary>
    /// Unique provider name or identifier (e.g. "vault").
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Resolves a secret reference from the underlying secret store.
    /// </summary>
    /// <param name="request">Resolution request containing the reference and execution context.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Resolution result containing the secret value or structured failure diagnostic.</returns>
    Task<SecretResolutionResult> ResolveSecretAsync(
        SecretResolutionRequest request,
        CancellationToken cancellationToken = default);
}
