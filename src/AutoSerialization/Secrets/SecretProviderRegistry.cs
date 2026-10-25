using System.Collections.Concurrent;

namespace AutoSerialization.Secrets;

/// <summary>
/// Thread-safe in-memory registry of secret providers.
/// </summary>
public sealed class SecretProviderRegistry : ISecretProviderRegistry
{
    private readonly ConcurrentDictionary<string, ISecretProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
    private volatile ISecretProvider? _defaultProvider;

    public ISecretProvider? DefaultProvider => _defaultProvider;

    public IReadOnlyCollection<ISecretProvider> RegisteredProviders => _providers.Values.ToArray();

    public void RegisterProvider(ISecretProvider provider, bool isDefault = false)
    {
        ArgumentNullException.ThrowIfNull(provider);

        _providers[provider.ProviderName] = provider;

        if (isDefault || _defaultProvider == null)
        {
            _defaultProvider = provider;
        }
    }

    public ISecretProvider? GetProvider(string? providerName)
    {
        if (string.IsNullOrWhiteSpace(providerName))
        {
            return _defaultProvider;
        }

        if (_providers.TryGetValue(providerName.Trim(), out var provider))
        {
            return provider;
        }

        return null;
    }
}
