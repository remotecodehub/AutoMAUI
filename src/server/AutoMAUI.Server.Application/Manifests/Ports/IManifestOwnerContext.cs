namespace AutoMAUI.Server.Application.Manifests.Ports;

/// <summary>
/// Application boundary supplying the current ownership/tenant scope and actor identity for manifest registry operations.
/// </summary>
public interface IManifestOwnerContext
{
    /// <summary>
    /// Gets the normalized ownership or tenant scope for the current operation.
    /// </summary>
    /// <returns>A non-empty owner/tenant scope identifier.</returns>
    string GetCurrentOwnerScope();

    /// <summary>
    /// Gets the actor identifier recorded in audit metadata for the current operation.
    /// </summary>
    /// <returns>A non-empty actor identifier.</returns>
    string GetCurrentActor();
}
