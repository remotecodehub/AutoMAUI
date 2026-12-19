using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO explicitly distinguishing manifest registration from package installation and execution authorization.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The current registered manifest version.</param>
/// <param name="LifecycleStatus">The server registry lifecycle status.</param>
/// <param name="PackageId">The declared package identifier.</param>
/// <param name="PackageVersion">The declared package version.</param>
/// <param name="DistributionType">The package distribution type.</param>
/// <param name="ExecutionTarget">The primary execution target.</param>
/// <param name="IsManifestRegistered">Whether the manifest is registered in the server registry.</param>
/// <param name="IsManifestActive">Whether the manifest registration is active.</param>
/// <param name="IsPackageInstalledOnHost">Whether the executable package implementation is installed on the host.</param>
/// <param name="IsExecutionAdapterAvailable">Whether an explicitly supported execution adapter is available.</param>
/// <param name="IsAuthorizedForExecution">Whether Server execution policy authorizes execution.</param>
/// <param name="AvailabilityNote">Safe explanation of the current availability state.</param>
public sealed record ManifestPackageAvailabilityResponse(
    string ManifestId,
    string Version,
    ManifestLifecycleStatus LifecycleStatus,
    string PackageId,
    string PackageVersion,
    string DistributionType,
    string ExecutionTarget,
    bool IsManifestRegistered,
    bool IsManifestActive,
    bool IsPackageInstalledOnHost,
    bool IsExecutionAdapterAvailable,
    bool IsAuthorizedForExecution,
    string AvailabilityNote);
