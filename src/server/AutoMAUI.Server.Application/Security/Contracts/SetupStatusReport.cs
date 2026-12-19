namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Aggregate progressive first-run setup report covering all 15 AutoMAUI Server operational milestones.
/// </summary>
/// <param name="EnvironmentName">Current ASP.NET Core environment name.</param>
/// <param name="CompletedCount">Number of completed stages.</param>
/// <param name="TotalStages">Total number of setup stages.</param>
/// <param name="RequiredCompletedCount">Number of completed required stages.</param>
/// <param name="RequiredTotalCount">Total number of required stages.</param>
/// <param name="IsBaselineOperational">True when all required stages are completed.</param>
/// <param name="EvaluatedAtUtc">UTC timestamp of evaluation.</param>
/// <param name="Stages">Ordered list of stage statuses.</param>
public sealed record SetupStatusReport(
    string EnvironmentName,
    int CompletedCount,
    int TotalStages,
    int RequiredCompletedCount,
    int RequiredTotalCount,
    bool IsBaselineOperational,
    DateTimeOffset EvaluatedAtUtc,
    IReadOnlyList<SetupStageStatus> Stages);
