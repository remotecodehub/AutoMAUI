using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Read-only EF Core health probe powering native ASP.NET Core Health Checks and progressive setup status
/// without exposing <see cref="AutoMauiDbContext"/> outside Infrastructure.
/// </summary>
internal sealed class EfSystemHealthProbe(
    AutoMauiDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider) : ISystemHealthProbe
{
    /// <summary>
    /// Checks SQLite connectivity and migration status.
    /// </summary>
    public async Task<DatabaseHealthProbeResult> CheckDatabaseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            if (!canConnect)
            {
                return new DatabaseHealthProbeResult(false, 0, 0, "Unable to connect to the SQLite database.");
            }

            var applied = (await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
            var pending = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();

            return new DatabaseHealthProbeResult(
                true,
                applied.Length,
                pending.Length,
                pending.Length == 0
                    ? $"SQLite database connected ({applied.Length} applied migrations)."
                    : $"SQLite database has {pending.Length} pending migration(s).");
        }
        catch (Exception)
        {
            return new DatabaseHealthProbeResult(false, 0, 0, "Database connectivity check failed.");
        }
    }

    /// <summary>
    /// Checks ASP.NET Core Identity tables, seeded roles, and Root administrator presence.
    /// </summary>
    public async Task<IdentityHealthProbeResult> CheckIdentityPersistenceAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var roleCount = await dbContext.Roles.AsNoTracking().CountAsync(cancellationToken);
            var userCount = await dbContext.Users.AsNoTracking().CountAsync(cancellationToken);
            var rootUsers = await userManager.GetUsersInRoleAsync(AutoMauiRoles.Root);
            var hasRoot = rootUsers.Count > 0;
            var rootMustChange = rootUsers.Any(static u => u.MustChangePassword);

            return new IdentityHealthProbeResult(
                IsAccessible: true,
                RoleCount: roleCount,
                UserCount: userCount,
                HasRootUser: hasRoot,
                RootMustChangePassword: rootMustChange,
                DiagnosticMessage: $"Identity persistence accessible ({roleCount} roles, {userCount} users, rootExists={hasRoot}).");
        }
        catch (Exception)
        {
            return new IdentityHealthProbeResult(false, 0, 0, false, false, "Identity persistence tables are not accessible.");
        }
    }

    /// <summary>
    /// Collects non-secret operational counts for the progressive setup status report.
    /// </summary>
    public async Task<OperationalSetupSnapshot> GetOperationalSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var activeApiKeys = (await dbContext.ApiKeys.AsNoTracking().ToListAsync(cancellationToken))
            .Count(k => !k.RevokedAtUtc.HasValue && (!k.ExpiresAtUtc.HasValue || k.ExpiresAtUtc.Value > now));

        var enabledProfiles = await dbContext.ProviderAccountProfiles
            .AsNoTracking()
            .CountAsync(p => p.IsEnabled, cancellationToken);

        var workflows = await dbContext.Workflows.AsNoTracking().CountAsync(cancellationToken);
        var manifests = await dbContext.CustomActionManifests.AsNoTracking().CountAsync(cancellationToken);

        var failed = (int)ProvisioningLifecycleState.Failed;
        var terminated = (int)ProvisioningLifecycleState.Terminated;
        var completed = (int)ProvisioningLifecycleState.Completed;
        var activeInstances = await dbContext.ProvisionedInferenceInstances
            .AsNoTracking()
            .CountAsync(i => i.State != failed && i.State != terminated && i.State != completed, cancellationToken);

        return new OperationalSetupSnapshot(activeApiKeys, enabledProfiles, workflows, manifests, activeInstances);
    }
}
