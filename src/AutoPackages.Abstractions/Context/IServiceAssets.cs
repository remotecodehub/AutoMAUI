namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Service-facing asset provider for accessing packaged static files and resources.
/// </summary>
public interface IServiceAssets
{
    /// <summary>
    /// Opens a readable stream for a packaged asset by its relative path within the assets container.
    /// </summary>
    /// <param name="relativePath">Relative path inside the assets directory.</param>
    /// <returns>A readable stream for the asset.</returns>
    Stream OpenAssetStream(string relativePath);

    /// <summary>
    /// Checks whether an asset exists at the specified relative path.
    /// </summary>
    /// <param name="relativePath">Relative path inside the assets directory.</param>
    /// <returns><c>true</c> if the asset exists; otherwise, <c>false</c>.</returns>
    bool AssetExists(string relativePath);
}

