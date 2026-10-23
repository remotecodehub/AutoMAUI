using AutoPackages.Abstractions.Metadata;

namespace AutoPackages;

/// <summary>
/// Inspection result containing structural and metadata information about a NuGet service package
/// without performing full validation.
/// </summary>
/// <param name="Metadata">Metadata parsed from the .nuspec manifest and package layout.</param>
/// <param name="IsMarkedAsService">Whether the package or its assemblies explicitly declare AutoSharp service markers.</param>
/// <param name="PackageEntries">List of all relative entry paths inside the package archive.</param>
/// <param name="DiscoveredServices">Service descriptors discovered during inspection, if any.</param>
public sealed record ServicePackageInfo(
    ServicePackageMetadata Metadata,
    bool IsMarkedAsService,
    IReadOnlyList<string> PackageEntries,
    IReadOnlyList<ServiceDescriptor>? DiscoveredServices = null);

