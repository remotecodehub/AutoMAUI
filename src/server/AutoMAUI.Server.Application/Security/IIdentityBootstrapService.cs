using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Idempotent startup service that seeds canonical RBAC roles/permission claims and creates the first-run Root administrator.
/// </summary>
public interface IIdentityBootstrapService
{
    /// <summary>
    /// Executes idempotent role seeding and first-run Root administrator creation.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IdentityBootstrapReport> BootstrapAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the most recently evaluated bootstrap status report, if bootstrap has executed.
    /// </summary>
    IdentityBootstrapReport? GetLatestReport();
}
