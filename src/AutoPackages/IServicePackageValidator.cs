namespace AutoPackages;

/// <summary>
/// Defines the contract for validating NuGet service packages (.nupkg) against the AutoSharp service contract.
/// </summary>
public interface IServicePackageValidator
{
    /// <summary>
    /// Validates a NuGet package file at the specified filesystem path.
    /// </summary>
    /// <param name="packagePath">The path to the .nupkg file.</param>
    /// <param name="options">Optional validation and safety options.</param>
    /// <returns>A validation result with classification, diagnostics, and extracted service descriptors.</returns>
    ServicePackageValidationResult Validate(string packagePath, ServicePackageValidationOptions? options = null);

    /// <summary>
    /// Validates a NuGet package stream.
    /// </summary>
    /// <param name="packageStream">The stream containing .nupkg bytes.</param>
    /// <param name="options">Optional validation and safety options.</param>
    /// <param name="packageDisplayName">Optional display name of the package for error messages.</param>
    /// <returns>A validation result with classification, diagnostics, and extracted service descriptors.</returns>
    ServicePackageValidationResult Validate(Stream packageStream, ServicePackageValidationOptions? options = null, string? packageDisplayName = null);
}

