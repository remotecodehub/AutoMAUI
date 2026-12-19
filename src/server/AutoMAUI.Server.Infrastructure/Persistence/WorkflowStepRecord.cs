namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Internal JSON storage representation for a declarative workflow step.
/// </summary>
/// <param name="Id">The step identifier.</param>
/// <param name="ActivityType">The declarative activity type.</param>
/// <param name="Name">The display name of the step.</param>
/// <param name="Parameters">The declarative parameters dictionary.</param>
internal sealed record WorkflowStepRecord(
    string Id,
    string ActivityType,
    string Name,
    Dictionary<string, string> Parameters);
