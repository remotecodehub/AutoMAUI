using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core repository for append-only, secret-free security audit entries.
/// </summary>
/// <param name="dbContext">AutoMAUI database context.</param>
internal sealed class EfSecurityAuditRepository(AutoMauiDbContext dbContext) : ISecurityAuditRepository
{
    /// <summary>
    /// Persists a single security audit entry.
    /// </summary>
    public async Task AddAsync(SecurityAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        dbContext.SecurityAuditEntries.Add(new SecurityAuditEntity
        {
            Id = entry.Id,
            EventType = entry.EventType,
            ActorUserId = entry.ActorUserId,
            TargetId = entry.TargetId,
            Succeeded = entry.Succeeded,
            Details = entry.Details,
            IpAddress = entry.IpAddress,
            OccurredAtUtc = entry.OccurredAtUtc
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Lists the most recent security audit entries ordered newest-first.
    /// </summary>
    public async Task<IReadOnlyList<SecurityAuditEntry>> ListRecentAsync(
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        var boundedLimit = Math.Clamp(limit, 1, 500);
        var entities = await dbContext.SecurityAuditEntries
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return entities
            .OrderByDescending(static e => e.OccurredAtUtc)
            .Take(boundedLimit)
            .Select(static e => new SecurityAuditEntry(
                e.Id,
                e.EventType,
                e.ActorUserId,
                e.TargetId,
                e.Succeeded,
                e.Details,
                e.IpAddress,
                e.OccurredAtUtc))
            .ToArray();
    }
}
