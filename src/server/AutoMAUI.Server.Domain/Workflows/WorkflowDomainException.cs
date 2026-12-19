namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Exception thrown when a workflow domain invariant is violated.
/// </summary>
public sealed class WorkflowDomainException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowDomainException"/> class with a message.
    /// </summary>
    /// <param name="message">The invariant violation message.</param>
    public WorkflowDomainException(string message)
        : base(message)
    {
        Errors = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowDomainException"/> class with validation errors.
    /// </summary>
    /// <param name="message">The summary message.</param>
    /// <param name="errors">The validation errors describing the invariant violation.</param>
    public WorkflowDomainException(string message, IReadOnlyList<WorkflowValidationError> errors)
        : base(message)
    {
        Errors = errors.ToArray();
    }

    /// <summary>
    /// Gets the structured validation errors associated with the domain failure.
    /// </summary>
    public IReadOnlyList<WorkflowValidationError> Errors { get; }
}
