namespace AutoPackages;

/// <summary>
/// Defines the contract for inspecting and extracting metadata from NuGet service packages (.nupkg)
/// without executing package code or resolving network dependencies.
/// </summary>
public interface IServicePackageReader
{
    /// <summary>
    /// Reads and inspects a NuGet service package from a file path.
    /// </summary>
    /// <param name="packagePath">The path to the .nupkg file.</param>
    /// <param name="options">Optional validation and safety limits.</param>
    /// <returns>Extracted service package information.</returns>
    ServicePackageInfo Read(string packagePath, ServicePackageValidationOptions? options = null);

    /// <summary>
    /// Reads and inspects a NuGet service package from a stream.
    /// </summary>
    /// <param name="packageStream">The stream containing .nupkg bytes.</param>
    /// <param name="options">Optional validation and safety limits.</param>
    /// <param name="packageDisplayName">Optional display name of the package for error messages.</param>
    /// <returns>Extracted service package information.</returns>
    ServicePackageInfo Read(Stream packageStream, ServicePackageValidationOptions? options = null, string? packageDisplayName = null);
}

