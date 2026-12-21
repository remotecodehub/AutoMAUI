namespace AutoMAUI.Client.Core.Services;

/// <summary>Default safe package discovery adapter for hosts without a supported package inventory integration.</summary>
public sealed class NoClientPackageDiscovery : IClientPackageDiscovery
{
    /// <inheritdoc />
    public Task<string?> FindInstalledVersionAsync(string packageId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<string?>(null);
    }
}
