namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents the outcome of validating a workflow definition against domain rules.
/// </summary>
public sealed class WorkflowValidationResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowValidationResult"/> class.
    /// </summary>
    /// <param name="errors">The collection of validation errors.</param>
    private WorkflowValidationResult(IReadOnlyList<WorkflowValidationError> errors)
    {
        Errors = errors;
    }

    /// <summary>
    /// Gets a value indicating whether validation succeeded with no errors.
    /// </summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>
    /// Gets the list of validation errors, empty when valid.
    /// </summary>
    public IReadOnlyList<WorkflowValidationError> Errors { get; }

    /// <summary>
    /// Creates a successful validation result.
    /// </summary>
    /// <returns>A valid <see cref="WorkflowValidationResult"/>.</returns>
    public static WorkflowValidationResult Valid() => new([]);

    /// <summary>
    /// Creates a failed validation result from the specified errors.
    /// </summary>
    /// <param name="errors">The validation errors encountered.</param>
    /// <returns>An invalid <see cref="WorkflowValidationResult"/>.</returns>
    public static WorkflowValidationResult Invalid(IReadOnlyList<WorkflowValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return new WorkflowValidationResult(errors.ToArray());
    }
}
