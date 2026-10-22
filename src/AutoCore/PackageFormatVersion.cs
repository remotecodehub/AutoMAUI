namespace AutoCore;

/// <summary>
/// Defines supported format versions for the portable AutoMAUI automation package container.
/// Note: Format version identifies the ZIP/manifest format and is distinct from the AutoSharp application version,
/// the execution runtime version, and the service contract version.
/// </summary>
public static class PackageFormatVersion
{
    /// <summary>
    /// Initial AutoMAUI v0.1 package format version.
    /// </summary>
    public const string V0_1 = "0.1";

    /// <summary>
    /// The default and current format version for newly generated packages.
    /// </summary>
    public const string Current = V0_1;

    /// <summary>
    /// The set of recognized and supported format versions in this runtime.
    /// </summary>
    public static readonly IReadOnlySet<string> SupportedVersions = new HashSet<string>(StringComparer.Ordinal)
    {
        V0_1
    };

    /// <summary>
    /// Checks whether the provided format version string is recognized and supported.
    /// </summary>
    public static bool IsSupported(string? version) =>
        !string.IsNullOrWhiteSpace(version) && SupportedVersions.Contains(version.Trim());

    /// <summary>
    /// Evaluates the compatibility of the declared format version against current runtime capabilities.
    /// </summary>
    public static PackageFormatCompatibilityResult CheckCompatibility(
        string? version,
        IEnumerable<IPackageFormatMigrator>? migrators = null,
        string? path = null) =>
        PackageFormatPolicy.CheckCompatibility(version, SupportedVersions, migrators, path);
}

