using AutoPackages.Abstractions;

namespace AutoPackages;

/// <summary>
/// Configures validation criteria and resource safety limits for service package inspection.
/// </summary>
public sealed class ServicePackageValidationOptions
{
    /// <summary>
    /// Target framework required by the consumer runtime. Defaults to "net10.0".
    /// </summary>
    public string TargetFramework { get; set; } = "net10.0";

    /// <summary>
    /// The collection of recognized service contract versions.
    /// Defaults to <see cref="ServiceContractVersion.SupportedVersions"/>.
    /// </summary>
    public IReadOnlySet<string> SupportedContractVersions { get; set; } = ServiceContractVersion.SupportedVersions;

    /// <summary>
    /// Whether to require the service identifier declared in <see cref="AutoSharpServiceAttribute"/>
    /// to strictly match the NuGet package identifier. Defaults to false.
    /// </summary>
    public bool RequireMatchingServiceId { get; set; } = false;

    /// <summary>
    /// Whether to enforce strict dependency validation for all dependencies declared in .nuspec.
    /// Defaults to true.
    /// </summary>
    public bool StrictDependencyValidation { get; set; } = true;

    /// <summary>
    /// Maximum number of archive entries allowed in the package. Defaults to 10,000.
    /// </summary>
    public int MaxEntryCount { get; set; } = 10_000;

    /// <summary>
    /// Maximum total uncompressed size allowed across all entries. Defaults to 250 MB.
    /// </summary>
    public long MaxTotalUncompressedSize { get; set; } = 250L * 1024L * 1024L;

    /// <summary>
    /// Maximum uncompressed size allowed for any single entry. Defaults to 100 MB.
    /// </summary>
    public long MaxSingleFileSize { get; set; } = 100L * 1024L * 1024L;
}

