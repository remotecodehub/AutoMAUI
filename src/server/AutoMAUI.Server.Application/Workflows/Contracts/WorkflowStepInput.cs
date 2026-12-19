namespace AutoMAUI.Server.Application.Workflows.Contracts;

/// <summary>
/// Application input describing a single declarative workflow step.
/// </summary>
/// <param name="Id">The step identifier unique within the revision.</param>
/// <param name="ActivityType">The declarative activity type identifier.</param>
/// <param name="Name">The human-readable step name.</param>
/// <param name="Parameters">Optional declarative parameters.</param>
public sealed record WorkflowStepInput(
    string Id,
    string ActivityType,
    string Name,
    IReadOnlyDictionary<string, string>? Parameters);
