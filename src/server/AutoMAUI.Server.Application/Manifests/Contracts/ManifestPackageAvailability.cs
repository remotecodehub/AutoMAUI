using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Distinguishes manifest registration and lifecycle status from host package installation and execution authorization.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="Version">The current registered manifest version.</param>
/// <param name="LifecycleStatus">The server registry lifecycle status.</param>
/// <param name="PackageId">The declared package identifier.</param>
/// <param name="PackageVersion">The declared package version.</param>
/// <param name="DistributionType">The package distribution type.</param>
/// <param name="ExecutionTarget">The declared execution target.</param>
/// <param name="IsManifestRegistered">Always <see langword="true"/> for a registered manifest.</param>
/// <param name="IsManifestActive"><see langword="true"/> only when <see cref="LifecycleStatus"/> is <see cref="ManifestLifecycleStatus.Active"/>.</param>
/// <param name="IsPackageInstalledOnHost">Whether a compatible implementation package is confirmed installed on the execution host.</param>
/// <param name="IsExecutionAdapterAvailable">Whether an explicitly supported execution adapter exists for this package.</param>
/// <param name="IsAuthorizedForExecution">Whether Server execution policy authorizes executing actions from this manifest.</param>
/// <param name="AvailabilityNote">Safe human-readable explanation of current registration vs. execution availability.</param>
public sealed record ManifestPackageAvailability(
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
