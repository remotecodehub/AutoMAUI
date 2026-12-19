using AutoMAUI.Server.Domain.Security;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Persistence port for append-only, secret-free security audit events.
/// </summary>
public interface ISecurityAuditRepository
{
    /// <summary>
    /// Persists a single security audit entry.
    /// </summary>
    /// <param name="entry">Audit entry to record.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task AddAsync(SecurityAuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the most recent security audit entries up to the specified limit.
    /// </summary>
    /// <param name="limit">Maximum number of entries to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<SecurityAuditEntry>> ListRecentAsync(int limit = 100, CancellationToken cancellationToken = default);
}
