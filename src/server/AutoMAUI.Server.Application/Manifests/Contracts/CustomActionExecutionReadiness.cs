namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Evaluates the five-gate execution readiness boundary for a manifest-backed custom action.
/// </summary>
/// <param name="IsPackageInstalled">Whether a compatible implementation package is installed in the target execution environment.</param>
/// <param name="HasAuthorizedExecutionAdapter">Whether an explicitly supported Elsa execution adapter is registered.</param>
/// <param name="IsAuthorizedByServerPolicy">Whether Server execution policy authorizes running this action.</param>
/// <param name="BlockingCode">Stable diagnostic error code when execution is blocked.</param>
/// <param name="BlockingReason">Safe human-readable reason explaining why execution is blocked.</param>
public sealed record CustomActionExecutionReadiness(
    bool IsPackageInstalled,
    bool HasAuthorizedExecutionAdapter,
    bool IsAuthorizedByServerPolicy,
    string? BlockingCode,
    string? BlockingReason)
{
    /// <summary>
    /// Gets a value indicating whether all runtime implementation, adapter, and policy gates are satisfied.
    /// </summary>
    public bool CanExecute => IsPackageInstalled && HasAuthorizedExecutionAdapter && IsAuthorizedByServerPolicy;
}
