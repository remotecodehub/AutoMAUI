namespace AutoPackages;

/// <summary>
/// Represents a package dependency declared within a NuGet service package manifest (.nuspec).
/// </summary>
/// <param name="Id">The unique package identifier of the dependency.</param>
/// <param name="Version">The version or version range constraint for the dependency.</param>
/// <param name="TargetFramework">The target framework group under which this dependency is declared, if applicable.</param>
public sealed record ServicePackageDependency(
    string Id,
    string? Version = null,
    string? TargetFramework = null);

/// <summary>
/// Represents a target framework dependency group in a .nuspec manifest.
/// </summary>
/// <param name="TargetFramework">The target framework moniker (e.g. "net10.0") or null for root/unconstrained dependencies.</param>
/// <param name="Dependencies">Collection of declared dependencies in this group.</param>
public sealed record ServicePackageDependencyGroup(
    string? TargetFramework,
    IReadOnlyList<ServicePackageDependency> Dependencies);

