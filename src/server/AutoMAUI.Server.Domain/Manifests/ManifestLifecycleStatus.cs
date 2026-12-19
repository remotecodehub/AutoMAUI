namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents the server registry lifecycle status of a registered custom action manifest.
/// </summary>
public enum ManifestLifecycleStatus
{
    /// <summary>
    /// The manifest is validated, registered, and active for discovery and workflow validation.
    /// </summary>
    Active = 0,

    /// <summary>
    /// The manifest remains persisted with its version history, but is disabled from new workflow validation and active use.
    /// </summary>
    Deactivated = 1,

    /// <summary>
    /// The manifest has been removed from active registry visibility while retaining historical versions and audit records.
    /// </summary>
    Removed = 2
}
