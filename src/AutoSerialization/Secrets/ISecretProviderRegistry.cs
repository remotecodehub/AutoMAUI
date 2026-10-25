namespace AutoSerialization.Secrets;

/// <summary>
/// Registry of available secret providers.
/// Enables routing secret requests by provider hint or to the default provider.
/// </summary>
public interface ISecretProviderRegistry
{
    /// <summary>
    /// Gets the default fallback provider when no provider hint is declared.
    /// </summary>
    ISecretProvider? DefaultProvider { get; }

    /// <summary>
    /// Registers a provider with the registry.
    /// </summary>
    /// <param name="provider">The secret provider instance.</param>
    /// <param name="isDefault">Whether this provider should be the default fallback.</param>
    void RegisterProvider(ISecretProvider provider, bool isDefault = false);

    /// <summary>
    /// Resolves a provider by name or hint (case-insensitive).
    /// If providerName is null or empty, returns the default provider.
    /// </summary>
    ISecretProvider? GetProvider(string? providerName);

    /// <summary>
    /// Gets all registered providers.
    /// </summary>
    IReadOnlyCollection<ISecretProvider> RegisteredProviders { get; }
}
