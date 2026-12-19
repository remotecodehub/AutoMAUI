using System.Text.RegularExpressions;

namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Evaluates domain invariants for workflow definitions and steps.
/// </summary>
public static partial class WorkflowDomainValidator
{
    /// <summary>
    /// Maximum allowed character length for a workflow name.
    /// </summary>
    public const int MaxNameLength = 120;

    /// <summary>
    /// Maximum allowed character length for a workflow description.
    /// </summary>
    public const int MaxDescriptionLength = 1000;

    /// <summary>
    /// Maximum allowed number of steps in a single workflow revision.
    /// </summary>
    public const int MaxStepCount = 100;

    /// <summary>
    /// Maximum allowed character length for a step identifier.
    /// </summary>
    public const int MaxStepIdLength = 64;

    /// <summary>
    /// Maximum allowed character length for an activity type identifier.
    /// </summary>
    public const int MaxActivityTypeLength = 128;

    /// <summary>
    /// Maximum allowed character length for a step display name.
    /// </summary>
    public const int MaxStepNameLength = 120;

    /// <summary>
    /// Maximum allowed number of parameters on a single step.
    /// </summary>
    public const int MaxStepParameterCount = 50;

    /// <summary>
    /// Maximum allowed character length for a step parameter key.
    /// </summary>
    public const int MaxParameterKeyLength = 64;

    /// <summary>
    /// Maximum allowed character length for a step parameter value.
    /// </summary>
    public const int MaxParameterValueLength = 2000;

    /// <summary>
    /// Validates workflow definition fields and steps against domain rules.
    /// </summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="description">The optional workflow description.</param>
    /// <param name="steps">The declarative steps comprising the workflow.</param>
    /// <returns>A <see cref="WorkflowValidationResult"/> describing any rule violations.</returns>
    public static WorkflowValidationResult ValidateDefinition(
        string? name,
        string? description,
        IReadOnlyList<WorkflowStep>? steps)
    {
        var errors = new List<WorkflowValidationError>();

        var trimmedName = (name ?? string.Empty).Trim();
        if (trimmedName.Length == 0)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.name.required",
                "name",
                "Workflow name is required."));
        }
        else if (trimmedName.Length > MaxNameLength)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.name.too_long",
                "name",
                $"Workflow name must not exceed {MaxNameLength} characters."));
        }

        var trimmedDescription = (description ?? string.Empty).Trim();
        if (trimmedDescription.Length > MaxDescriptionLength)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.description.too_long",
                "description",
                $"Workflow description must not exceed {MaxDescriptionLength} characters."));
        }

        if (steps is null || steps.Count == 0)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.steps.required",
                "steps",
                "Workflow must contain at least one step."));
        }
        else
        {
            if (steps.Count > MaxStepCount)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.steps.too_many",
                    "steps",
                    $"Workflow must not contain more than {MaxStepCount} steps."));
            }

            ValidateSteps(steps, errors);
        }

        return errors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(errors);
    }

    /// <summary>
    /// Normalizes a workflow name for case-insensitive uniqueness comparisons.
    /// </summary>
    /// <param name="name">The raw workflow name.</param>
    /// <returns>The trimmed, upper-invariant normalized workflow name.</returns>
    public static string NormalizeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToUpperInvariant();
    }

    /// <summary>
    /// Validates each declarative step and enforces step identifier uniqueness.
    /// </summary>
    /// <param name="steps">The steps to inspect.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateSteps(IReadOnlyList<WorkflowStep> steps, List<WorkflowValidationError> errors)
    {
        var seenStepIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var prefix = $"steps[{index}]";

            if (step is null)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.null",
                    prefix,
                    "Workflow step cannot be null."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(step.Id))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.id.required",
                    $"{prefix}.id",
                    "Step identifier is required."));
            }
            else if (step.Id.Length > MaxStepIdLength || !SafeIdentifierRegex().IsMatch(step.Id))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.id.invalid",
                    $"{prefix}.id",
                    $"Step identifier must be 1-{MaxStepIdLength} characters using letters, digits, '.', '_', or '-'."));
            }
            else if (!seenStepIds.Add(step.Id))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.id.duplicate",
                    $"{prefix}.id",
                    $"Duplicate step identifier '{step.Id}'."));
            }

            if (string.IsNullOrWhiteSpace(step.ActivityType))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.activity_type.required",
                    $"{prefix}.activityType",
                    "Step activity type is required."));
            }
            else if (step.ActivityType.Length > MaxActivityTypeLength || !SafeIdentifierRegex().IsMatch(step.ActivityType))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.activity_type.invalid",
                    $"{prefix}.activityType",
                    $"Step activity type must be 1-{MaxActivityTypeLength} characters using letters, digits, '.', '_', or '-'."));
            }

            if (string.IsNullOrWhiteSpace(step.Name))
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.name.required",
                    $"{prefix}.name",
                    "Step name is required."));
            }
            else if (step.Name.Length > MaxStepNameLength)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.name.too_long",
                    $"{prefix}.name",
                    $"Step name must not exceed {MaxStepNameLength} characters."));
            }

            ValidateStepParameters(step.Parameters, prefix, errors);
        }
    }

    /// <summary>
    /// Validates bounded key/value parameters for a single workflow step.
    /// </summary>
    /// <param name="parameters">The step parameters dictionary.</param>
    /// <param name="stepPrefix">The field path prefix for the owning step.</param>
    /// <param name="errors">The target error list.</param>
    private static void ValidateStepParameters(
        IReadOnlyDictionary<string, string> parameters,
        string stepPrefix,
        List<WorkflowValidationError> errors)
    {
        if (parameters.Count > MaxStepParameterCount)
        {
            errors.Add(new WorkflowValidationError(
                "workflow.step.parameters.too_many",
                $"{stepPrefix}.parameters",
                $"Step must not define more than {MaxStepParameterCount} parameters."));
            return;
        }

        foreach (var (key, value) in parameters)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > MaxParameterKeyLength)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.parameter.key.invalid",
                    $"{stepPrefix}.parameters",
                    $"Parameter key must be 1-{MaxParameterKeyLength} non-whitespace characters."));
            }

            if (value is not null && value.Length > MaxParameterValueLength)
            {
                errors.Add(new WorkflowValidationError(
                    "workflow.step.parameter.value.too_long",
                    $"{stepPrefix}.parameters.{key}",
                    $"Parameter value for '{key}' must not exceed {MaxParameterValueLength} characters."));
            }
        }
    }

    /// <summary>
    /// Compiled regular expression matching safe declarative identifiers.
    /// </summary>
    /// <returns>The compiled identifier <see cref="Regex"/>.</returns>
    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._-]*$")]
    private static partial Regex SafeIdentifierRegex();
}
