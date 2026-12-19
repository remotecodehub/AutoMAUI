namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Aggregate progressive first-run setup report from <c>GET /api/v1/setup/status</c>.</summary>
public sealed record SetupStatusReport(
    string EnvironmentName,
    int CompletedCount,
    int TotalStages,
    int RequiredCompletedCount,
    int RequiredTotalCount,
    bool IsBaselineOperational,
    DateTimeOffset EvaluatedAtUtc,
    IReadOnlyList<SetupStageStatus> Stages);
