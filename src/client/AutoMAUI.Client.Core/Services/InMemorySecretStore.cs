using System.Collections.Concurrent;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Ephemeral in-memory fallback implementation of <see cref="ISecretStore"/> for tests and non-persistent hosts.
/// Never writes secrets to disk or browser local storage.
/// </summary>
/// <param name="isSupported">Whether this store advertises secret-storage capability.</param>
public sealed class InMemorySecretStore(bool isSupported = false) : ISecretStore
{
    /// <summary>Ephemeral in-memory key/value map.</summary>
    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool IsSupported => isSupported;

    /// <inheritdoc />
    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc />
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        _values[key] = value;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        _values.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
