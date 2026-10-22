namespace AutoPackages.Abstractions;

/// <summary>
/// Defines supported service contract compatibility versions for AutoSharp plugins.
/// Distinguishes contract compatibility from the SDK NuGet package version, third-party package version,
/// and automation container format version.
/// </summary>
public static class ServiceContractVersion
{
    /// <summary>
    /// Initial AutoSharp service contract version 1.0.
    /// </summary>
    public const string V1_0 = "1.0";

    /// <summary>
    /// Default and current service contract version expected and produced by this SDK release.
    /// </summary>
    public const string Current = V1_0;

    /// <summary>
    /// Set of recognized and supported service contract versions in this runtime/SDK.
    /// </summary>
    public static readonly IReadOnlySet<string> SupportedVersions = new HashSet<string>(StringComparer.Ordinal)
    {
        V1_0
    };

    /// <summary>
    /// Checks whether the provided contract version string is recognized and supported.
    /// </summary>
    /// <param name="version">The contract version string to check.</param>
    /// <returns><c>true</c> if supported; otherwise, <c>false</c>.</returns>
    public static bool IsSupported(string? version) =>
        !string.IsNullOrWhiteSpace(version) && SupportedVersions.Contains(version.Trim());
}

