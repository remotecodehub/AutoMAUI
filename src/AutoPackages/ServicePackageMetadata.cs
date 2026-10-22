namespace AutoPackages;

/// <summary>
/// Contains metadata extracted from the .nuspec manifest and package layout of a NuGet package.
/// </summary>
public sealed record ServicePackageMetadata(
    string PackageId,
    string PackageVersion,
    string? Title = null,
    string? Description = null,
    string? Authors = null,
    string? License = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? TargetFrameworks = null,
    IReadOnlyList<ServicePackageDependencyGroup>? DependencyGroups = null,
    IReadOnlyList<ServicePackageDependency>? AllDependencies = null,
    IReadOnlyList<string>? AssemblyFiles = null);

