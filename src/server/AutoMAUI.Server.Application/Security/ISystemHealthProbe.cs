namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Read-only infrastructure health probe exposing safe non-secret database, migration, and Identity persistence readiness
/// for native ASP.NET Core Health Checks without leaking EF Core types to the HTTP host.
/// </summary>
public interface ISystemHealthProbe
{
    /// <summary>
    /// Checks SQLite connectivity and pending EF Core migrations.
    /// </summary>
    Task<DatabaseHealthProbeResult> CheckDatabaseAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether ASP.NET Core Identity tables are queryable and whether roles and a Root administrator exist.
    /// </summary>
    Task<IdentityHealthProbeResult> CheckIdentityPersistenceAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns aggregate non-secret counts for progressive setup status evaluation.
    /// </summary>
    Task<OperationalSetupSnapshot> GetOperationalSnapshotAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Result of probing SQLite connectivity and EF Core migration state.
/// </summary>
public sealed record DatabaseHealthProbeResult(
    bool CanConnect,
    int AppliedMigrationCount,
    int PendingMigrationCount,
    string DiagnosticMessage);

/// <summary>
/// Result of probing Identity persistence tables.
/// </summary>
public sealed record IdentityHealthProbeResult(
    bool IsAccessible,
    int RoleCount,
    int UserCount,
    bool HasRootUser,
    bool RootMustChangePassword,
    string DiagnosticMessage);

/// <summary>
/// Non-secret operational counts used by progressive setup status evaluation.
/// </summary>
public sealed record OperationalSetupSnapshot(
    int ActiveApiKeyCount,
    int EnabledProviderProfileCount,
    int WorkflowDefinitionCount,
    int RegisteredManifestCount,
    int ActiveProvisionedInstanceCount);
