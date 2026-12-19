using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Activities;

/// <summary>
/// Application-owned catalog describing recognized, executable, and unimplemented workflow activities.
/// </summary>
public interface IActivityCatalog
{
    /// <summary>
    /// Returns all entries currently registered in the activity catalog.
    /// </summary>
    /// <returns>A read-only list of catalog entries.</returns>
    IReadOnlyList<ActivityCatalogEntry> GetAll();

    /// <summary>
    /// Looks up a catalog entry by its canonical activity identifier.
    /// </summary>
    /// <param name="activityType">The activity type identifier to search for.</param>
    /// <returns>The matching <see cref="ActivityCatalogEntry"/>, or <see langword="null"/> if unrecognized.</returns>
    ActivityCatalogEntry? Find(string activityType);

    /// <summary>
    /// Validates that every step references an executable catalog activity with valid required and allowed parameters.
    /// </summary>
    /// <param name="steps">The workflow steps to validate for runtime execution.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any execution-readiness violations.</returns>
    WorkflowValidationResult ValidateStepsForExecution(IReadOnlyList<WorkflowStep> steps);
}
