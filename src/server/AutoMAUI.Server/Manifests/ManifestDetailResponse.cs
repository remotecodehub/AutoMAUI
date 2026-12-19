using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO representing a registered custom action manifest with its lifecycle status and latest version details.
/// </summary>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="OwnerScope">The ownership/tenant scope owning this registration.</param>
/// <param name="CurrentVersion">The latest SemVer 2.0.0 version string.</param>
/// <param name="SchemaVersion">The custom manifest schema version.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The manifest description.</param>
/// <param name="Publisher">The publisher name.</param>
/// <param name="Status">The current lifecycle status.</param>
/// <param name="ConcurrencyVersion">The optimistic concurrency version token.</param>
/// <param name="CreatedAtUtc">The initial registration timestamp.</param>
/// <param name="UpdatedAtUtc">The last-updated timestamp.</param>
/// <param name="DeactivatedAtUtc">The deactivation timestamp, if deactivated.</param>
/// <param name="RemovedAtUtc">The removal timestamp, if removed.</param>
/// <param name="VersionCount">The total number of immutable versions stored.</param>
/// <param name="LatestVersion">Full details of the latest registered version.</param>
public sealed record ManifestDetailResponse(
    string ManifestId,
    string OwnerScope,
    string CurrentVersion,
    string SchemaVersion,
    string DisplayName,
    string Description,
    string Publisher,
    ManifestLifecycleStatus Status,
    int ConcurrencyVersion,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? DeactivatedAtUtc,
    DateTimeOffset? RemovedAtUtc,
    int VersionCount,
    ManifestVersionDetailResponse LatestVersion);
