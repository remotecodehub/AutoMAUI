namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Status of a single stage in the Server progressive setup checklist.</summary>
public sealed record SetupStageStatus(
    int StageNumber,
    string Key,
    string Title,
    bool Completed,
    bool Required,
    string Status,
    string Details);
