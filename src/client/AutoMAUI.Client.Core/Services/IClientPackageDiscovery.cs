namespace AutoMAUI.Client.Core.Services;

/// <summary>Discovers installed package evidence without loading or executing package contents.</summary>
public interface IClientPackageDiscovery
{
    /// <summary>Returns a discovered installed package version, or null when this host has no evidence.</summary>
    Task<string?> FindInstalledVersionAsync(string packageId, CancellationToken cancellationToken = default);
}
