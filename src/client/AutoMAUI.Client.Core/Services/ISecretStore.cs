namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Host-provided abstraction for storing client-side secrets (such as desktop administrative keys).
/// Browser WebAssembly hosts must never persist secrets in local storage.
/// </summary>
public interface ISecretStore
{
    /// <summary>Gets a value indicating whether persistent secure storage is supported on this host.</summary>
    bool IsSupported { get; }

    /// <summary>Retrieves a stored secret value by key, or <see langword="null"/> if absent.</summary>
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Persists a secret value securely under <paramref name="key"/>.</summary>
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>Removes a stored secret by key.</summary>
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}
