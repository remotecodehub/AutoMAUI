namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity representing a tracked workflow execution record.
/// </summary>
internal sealed class WorkflowExecutionEntity
{
    /// <summary>
    /// Gets or sets the unique execution record identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the owning workflow definition identifier.
    /// </summary>
    public Guid WorkflowDefinitionId { get; set; }

    /// <summary>
    /// Gets or sets the associated immutable workflow revision identifier.
    /// </summary>
    public Guid WorkflowRevisionId { get; set; }

    /// <summary>
    /// Gets or sets the revision number executed.
    /// </summary>
    public int RevisionNumber { get; set; }

    /// <summary>
    /// Gets or sets the persisted execution status value.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets the optional runtime instance correlation identifier assigned by Elsa.
    /// </summary>
    public string? RuntimeInstanceId { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the execution record was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC timestamp when execution started.
    /// </summary>
    public DateTimeOffset? StartedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC timestamp when execution completed.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets an optional safe failure summary.
    /// </summary>
    public string? FailureMessage { get; set; }

    /// <summary>
    /// Gets or sets the optional serialized JSON dictionary of safe execution outputs and metadata.
    /// </summary>
    public string? OutputsJson { get; set; }
}
