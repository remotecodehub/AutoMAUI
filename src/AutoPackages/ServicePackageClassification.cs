namespace AutoPackages;

/// <summary>
/// Categorizes the recognition, validity, and compatibility status of an evaluated NuGet package.
/// </summary>
public enum ServicePackageClassification
{
    /// <summary>
    /// Package is an ordinary NuGet library that does not declare or satisfy the AutoSharp service package contract.
    /// It is rejected cleanly as a non-service without misleading error diagnostics.
    /// </summary>
    NotAServicePackage = 0,

    /// <summary>
    /// Package is a verified, fully compliant AutoSharp service package compatible with the target runtime and contract.
    /// </summary>
    Valid = 1,

    /// <summary>
    /// Package attempts or declares to be an AutoSharp service, but contains invalid or malformed markers,
    /// inconsistent metadata, or invalid dependencies.
    /// </summary>
    Invalid = 2,

    /// <summary>
    /// Package is recognized as a service package, but targets an unsupported contract version or an incompatible
    /// target framework for the current consumer runtime.
    /// </summary>
    Incompatible = 3,

    /// <summary>
    /// Package archive is corrupted, unreadable, or missing essential container files such as .nuspec.
    /// </summary>
    Corrupted = 4
}

