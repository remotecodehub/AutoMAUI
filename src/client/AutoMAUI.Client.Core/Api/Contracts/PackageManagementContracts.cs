namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Describes a declarative package without granting permission to load or execute it.</summary>
public sealed record ClientPackageMetadata(string PackageId, string Version, string DistributionType, string Runtime, string ExecutionTarget, IReadOnlyList<string> SupportedPlatforms, IReadOnlyList<ClientPackageDependency> Dependencies, IReadOnlyList<string> Capabilities, string Sha256, bool RequiresUserApprovalToInstall, string? MinimumServerVersion = null, string? MaximumServerVersion = null, string? RequiredServerApiVersion = null);
/// <summary>Describes a package dependency and its declared version range.</summary>
public sealed record ClientPackageDependency(string Id, string VersionRange, bool Required);
/// <summary>Represents package availability based on registry and explicit host discovery evidence.</summary>
public enum ClientPackageState { Installed, Missing, UpdateAvailable, Disabled, Deprecated, Incompatible }
/// <summary>Separates registry, local installation, compatibility, and execution readiness.</summary>
public sealed record ClientPackageAvailability(ClientPackageState State, bool IsRegistered, bool IsInstalledOnCurrentHost, bool IsCompatibleWithCurrentHost, bool IsExecutableOnCurrentHost, string Diagnostic);
