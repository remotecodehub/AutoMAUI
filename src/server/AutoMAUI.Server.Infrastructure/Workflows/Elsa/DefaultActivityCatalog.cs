using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Provides the canonical Stage 03 activity catalog distinguishing executable, planned, and unknown activities.
/// </summary>
internal sealed class DefaultActivityCatalog : IActivityCatalog
{
    /// <summary>
    /// Built-in catalog entries keyed by case-insensitive activity type identifier.
    /// </summary>
    private static readonly Dictionary<string, ActivityCatalogEntry> Entries = CreateEntries();

    /// <summary>
    /// Returns all entries currently registered in the activity catalog.
    /// </summary>
    /// <returns>A read-only list of catalog entries.</returns>
    public IReadOnlyList<ActivityCatalogEntry> GetAll() => Entries.Values.ToArray();

    /// <summary>
    /// Looks up a catalog entry by its canonical activity identifier.
    /// </summary>
    /// <param name="activityType">The activity type identifier to search for.</param>
    /// <returns>The matching <see cref="ActivityCatalogEntry"/>, or <see langword="null"/> if unrecognized.</returns>
    public ActivityCatalogEntry? Find(string activityType)
    {
        if (string.IsNullOrWhiteSpace(activityType))
        {
            return null;
        }

        return Entries.GetValueOrDefault(activityType.Trim());
    }

    /// <summary>
    /// Validates that every step references an executable catalog activity with valid required and allowed parameters.
    /// </summary>
    /// <param name="steps">The workflow steps to validate for runtime execution.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any execution-readiness violations.</returns>
    public WorkflowValidationResult ValidateStepsForExecution(IReadOnlyList<WorkflowStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        var errors = new List<WorkflowValidationError>();

        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var prefix = $"steps[{index}]";
            var entry = Find(step.ActivityType);

            if (entry is null)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.unsupported",
                    $"{prefix}.activityType",
                    $"Activity type '{step.ActivityType}' is not recognized by the server activity catalog."));
                continue;
            }

            if (entry.SupportStatus != ActivitySupportStatus.Executable)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.not_implemented",
                    $"{prefix}.activityType",
                    $"Activity type '{step.ActivityType}' is recognized but not yet implemented for execution."));
                continue;
            }

            ValidateStepArguments(entry, step, prefix, errors);
        }

        return errors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(errors);
    }

    /// <summary>
    /// Validates required and allowed parameter keys for a single executable step.
    /// </summary>
    /// <param name="entry">The catalog entry describing the activity contract.</param>
    /// <param name="step">The step under validation.</param>
    /// <param name="prefix">The field path prefix for error reporting.</param>
    /// <param name="errors">The target list collecting validation errors.</param>
    private static void ValidateStepArguments(
        ActivityCatalogEntry entry,
        WorkflowStep step,
        string prefix,
        List<WorkflowValidationError> errors)
    {
        foreach (var requiredKey in entry.RequiredParameters)
        {
            if (!step.Parameters.TryGetValue(requiredKey, out var value) || string.IsNullOrWhiteSpace(value))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.required",
                    $"{prefix}.parameters.{requiredKey}",
                    $"Activity '{entry.ActivityType}' requires a non-empty '{requiredKey}' parameter."));
            }
        }

        var allowed = new HashSet<string>(entry.AllowedParameters, StringComparer.Ordinal);
        foreach (var key in step.Parameters.Keys)
        {
            if (!allowed.Contains(key))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.activity.parameter.unsupported",
                    $"{prefix}.parameters.{key}",
                    $"Parameter '{key}' is not supported by activity '{entry.ActivityType}'."));
            }
        }
    }

    /// <summary>
    /// Constructs the initial Stage 03 activity catalog table.
    /// </summary>
    /// <returns>A case-insensitive dictionary of activity catalog entries.</returns>
    private static Dictionary<string, ActivityCatalogEntry> CreateEntries()
    {
        ActivityCatalogEntry[] list =
        [
            new(
                "core.noop",
                "No-Operation",
                ActivitySupportStatus.Executable,
                RequiredParameters: [],
                AllowedParameters: ["label"]),
            new(
                "core.log",
                "Structured Log",
                ActivitySupportStatus.Executable,
                RequiredParameters: ["message"],
                AllowedParameters: ["message", "level"]),
            new(
                "http.request",
                "HTTP Request",
                ActivitySupportStatus.NotImplemented,
                RequiredParameters: [],
                AllowedParameters: []),
            new(
                "delay",
                "Delay",
                ActivitySupportStatus.NotImplemented,
                RequiredParameters: [],
                AllowedParameters: []),
            new(
                "data.transform",
                "Data Transform",
                ActivitySupportStatus.NotImplemented,
                RequiredParameters: [],
                AllowedParameters: [])
        ];

        return list.ToDictionary(static entry => entry.ActivityType, StringComparer.OrdinalIgnoreCase);
    }
}
