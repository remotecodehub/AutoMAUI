namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Status of a single stage in the progressive first-run AutoMAUI Server setup checklist.
/// </summary>
/// <param name="StageNumber">1-based stage order (1..15).</param>
/// <param name="Key">Stable machine-readable stage identifier.</param>
/// <param name="Title">Human-readable stage title.</param>
/// <param name="Completed">Whether the stage is satisfied.</param>
/// <param name="Required">Whether the stage is required for baseline operational readiness.</param>
/// <param name="Status">Safe non-secret status label (<c>Completed</c>, <c>Pending</c>, <c>Optional</c>, <c>Warning</c>).</param>
/// <param name="Details">Safe actionable guidance without exposing secrets.</param>
public sealed record SetupStageStatus(
    int StageNumber,
    string Key,
    string Title,
    bool Completed,
    bool Required,
    string Status,
    string Details);
