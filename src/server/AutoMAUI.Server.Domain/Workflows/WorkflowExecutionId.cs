namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Strongly typed identifier for a workflow execution record.
/// </summary>
/// <param name="Value">The underlying globally unique identifier.</param>
public readonly record struct WorkflowExecutionId(Guid Value)
{
    /// <summary>
    /// Gets a value indicating whether the identifier is empty.
    /// </summary>
    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>
    /// Creates a new unique <see cref="WorkflowExecutionId"/>.
    /// </summary>
    /// <returns>A newly generated workflow execution identifier.</returns>
    public static WorkflowExecutionId New() => new(Guid.NewGuid());

    /// <summary>
    /// Returns the canonical string representation of the underlying identifier.
    /// </summary>
    /// <returns>The GUID string representation.</returns>
    public override string ToString() => Value.ToString();
}
