namespace AutoPackages;

/// <summary>
/// Stable diagnostic error, warning, and informational codes for NuGet service package inspection and validation.
/// </summary>
public static class ServicePackageDiagnosticCodes
{
    // Archive and package container
    /// <summary>Package file or stream was not found or is null/empty.</summary>
    public const string PackageNotFound = "SPK001";

    /// <summary>Package archive is unreadable, corrupted, or not a valid ZIP/NuGet package.</summary>
    public const string CorruptPackageArchive = "SPK002";

    /// <summary>Package archive does not contain a .nuspec manifest.</summary>
    public const string MissingNuspec = "SPK003";

    /// <summary>Package .nuspec manifest is malformed XML or has an invalid structure.</summary>
    public const string InvalidNuspec = "SPK004";

    /// <summary>Package identity (id) is missing or whitespace in .nuspec.</summary>
    public const string MissingPackageIdentity = "SPK005";

    /// <summary>Package identity (id) violates NuGet naming conventions.</summary>
    public const string InvalidPackageIdentity = "SPK006";

    /// <summary>Package version is missing or whitespace in .nuspec.</summary>
    public const string MissingPackageVersion = "SPK007";

    /// <summary>Package version string is not a valid semantic version.</summary>
    public const string InvalidPackageVersion = "SPK008";

    // Service classification and marker
    /// <summary>The package is an ordinary NuGet library and does not satisfy the AutoSharp service package contract.</summary>
    public const string NotAServicePackage = "SPK010";

    /// <summary>The package declares service intent but lacks the required [AutoSharpService] attribute marker.</summary>
    public const string MissingServiceMarker = "SPK011";

    /// <summary>Service marker attribute contains malformed or invalid declarations.</summary>
    public const string InvalidServiceMarker = "SPK012";

    /// <summary>Assembly contains service marker attribute but lacks an implementation of IAutoSharpService.</summary>
    public const string MissingServiceImplementation = "SPK013";

    /// <summary>Declared service identity is inconsistent or diverges from package identity rules.</summary>
    public const string InconsistentServiceIdentity = "SPK014";

    // Framework and assembly presence
    /// <summary>Package contains no assemblies under lib/ directory.</summary>
    public const string MissingTargetFramework = "SPK020";

    /// <summary>Package does not target any framework compatible with the consumer runtime.</summary>
    public const string IncompatibleTargetFramework = "SPK021";

    /// <summary>Expected assembly file declared in manifest was not found in the package container.</summary>
    public const string MissingAssemblyFile = "SPK022";

    /// <summary>Assembly file could not be read or contains invalid PE/ECMA-335 metadata.</summary>
    public const string InvalidAssemblyMetadata = "SPK023";

    // Dependencies
    /// <summary>Package does not declare a dependency on AutoPackages.Abstractions.</summary>
    public const string MissingSdkDependency = "SPK030";

    /// <summary>Declared package dependency has an invalid identifier.</summary>
    public const string InvalidDependency = "SPK031";

    /// <summary>Declared package dependency has an invalid version or version range constraint.</summary>
    public const string InvalidDependencyVersion = "SPK032";

    /// <summary>Declared package dependencies contain conflicting version constraints.</summary>
    public const string ConflictingDependencies = "SPK033";

    // Contract and metadata
    /// <summary>Service targets an unsupported service contract version.</summary>
    public const string UnsupportedContractVersion = "SPK040";

    /// <summary>Service public metadata validation failed (actions, parameters, outputs, properties, or capabilities).</summary>
    public const string InvalidServiceMetadata = "SPK041";

    // Resource limits
    /// <summary>Package exceeds maximum entry count or uncompressed size limits.</summary>
    public const string ResourceSafetyViolation = "SPK050";
}

