using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Evaluates the 15-stage progressive first-run AutoMAUI Server setup status without exposing secrets.
/// </summary>
public interface ISetupStatusService
{
    /// <summary>
    /// Computes the current progressive setup status report.
    /// </summary>
    Task<SetupStatusReport> GetStatusAsync(CancellationToken cancellationToken = default);
}
