namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Records an auditable registry lifecycle event for a custom action manifest.
/// </summary>
/// <param name="Id">The unique audit entry identifier.</param>
/// <param name="RegistrationId">The owning manifest registration identifier.</param>
/// <param name="ManifestId">The stable manifest identifier.</param>
/// <param name="OwnerScope">The tenant or owner scope associated with the manifest.</param>
/// <param name="Action">The lifecycle action performed (Registered, VersionAdded, Deactivated, Removed).</param>
/// <param name="Version">The manifest version affected by the action, if applicable.</param>
/// <param name="Actor">The actor identifier recorded for the operation.</param>
/// <param name="OccurredAtUtc">The UTC timestamp when the operation occurred.</param>
/// <param name="Details">Optional safe diagnostic summary for the audit entry.</param>
public sealed record ManifestAuditEntry(
    Guid Id,
    Guid RegistrationId,
    string ManifestId,
    string OwnerScope,
    string Action,
    string? Version,
    string Actor,
    DateTimeOffset OccurredAtUtc,
    string? Details);
