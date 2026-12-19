namespace AutoMAUI.Server.Application.Workflows.Ports;

/// <summary>
/// Exception thrown by a persistence adapter when a uniqueness or revision constraint conflict occurs.
/// </summary>
public sealed class WorkflowConflictException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowConflictException"/> class.
    /// </summary>
    /// <param name="message">A description of the persistence conflict.</param>
    /// <param name="innerException">The optional underlying provider exception.</param>
    public WorkflowConflictException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
