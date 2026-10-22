namespace AutoCore;

/// <summary>
/// Defines supported format versions for the portable AutoMAUI automation package container.
/// Note: Format version identifies the ZIP/manifest format and is distinct from the AutoSharp application version.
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
    /// Full migration and multi-version compatibility policies are defined in Issue #16.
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
}

