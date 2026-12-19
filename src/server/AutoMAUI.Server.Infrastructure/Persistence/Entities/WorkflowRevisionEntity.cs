namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity representing an immutable workflow revision snapshot.
/// </summary>
internal sealed class WorkflowRevisionEntity
{
    /// <summary>
    /// Gets or sets the unique revision identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the owning workflow definition identifier.
    /// </summary>
    public Guid WorkflowDefinitionId { get; set; }

    /// <summary>
    /// Gets or sets the 1-based revision number unique per workflow.
    /// </summary>
    public int RevisionNumber { get; set; }

    /// <summary>
    /// Gets or sets the workflow name captured in this revision.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the workflow description captured in this revision.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the serialized JSON payload of declarative workflow steps.
    /// </summary>
    public string StepsJson { get; set; } = "[]";

    /// <summary>
    /// Gets or sets the UTC creation timestamp for this revision.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the navigation reference to the owning workflow definition.
    /// </summary>
    public WorkflowDefinitionEntity WorkflowDefinition { get; set; } = null!;
}
