namespace AutoMAUI.Server.Application.Provisioning.Contracts;

/// <summary>
/// Structured outcome of archiving/removing a local historical instance record.
/// Clearly reports whether remote resource cleanup was verified.
/// </summary>
public sealed record ArchiveInstanceResult(
    Guid InstanceId,
    bool Archived,
    bool RemoteCleanupVerified,
    string DiagnosticMessage,
    DateTimeOffset ArchivedAtUtc);

/// <summary>
/// Structured report produced by reconciling stale, orphaned, or failed instance records.
/// </summary>
public sealed record ReconcileInstancesReport(
    int EvaluatedCount,
    int ReconciledToFailedCount,
    int DisconnectedCount,
    IReadOnlyList<string> Actions,
    DateTimeOffset ReconciledAtUtc);
