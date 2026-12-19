using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO summarizing a registered custom action manifest in list views.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="CurrentVersion">The latest SemVer 2.0.0 version.</param>
/// <param name="SchemaVersion">The custom manifest schema version.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The manifest description.</param>
/// <param name="Publisher">The publisher name.</param>
/// <param name="Status">The current lifecycle status.</param>
/// <param name="PackageId">The declared package identifier.</param>
/// <param name="DistributionType">The package distribution type.</param>
/// <param name="ExecutionTarget">The primary execution target.</param>
/// <param name="ActionCount">The number of declared actions in the latest version.</param>
/// <param name="VersionCount">The total number of immutable versions registered.</param>
/// <param name="ConcurrencyVersion">The current optimistic concurrency version.</param>
/// <param name="CreatedAtUtc">The UTC creation timestamp.</param>
/// <param name="UpdatedAtUtc">The UTC last-updated timestamp.</param>
public sealed record ManifestSummaryResponse(
    string ManifestId,
    string CurrentVersion,
    string SchemaVersion,
    string DisplayName,
    string Description,
    string Publisher,
    ManifestLifecycleStatus Status,
    string PackageId,
    string DistributionType,
    string ExecutionTarget,
    int ActionCount,
    int VersionCount,
    int ConcurrencyVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
