namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Exception thrown by a workflow activity when a safe, user-reportable execution or policy failure occurs.
/// </summary>
/// <param name="safeMessage">A sanitized failure message safe to persist and return in execution diagnostics.</param>
/// <param name="innerException">An optional underlying exception for internal structured logging only.</param>
internal sealed class WorkflowActivityExecutionException(
    string safeMessage,
    Exception? innerException = null) : Exception(safeMessage, innerException)
{
    /// <summary>
    /// Gets the sanitized failure message safe to expose in persisted execution records.
    /// </summary>
    public string SafeMessage { get; } = safeMessage;
}
