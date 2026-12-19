namespace AutoMAUI.Server.Infrastructure.Persistence.Entities;

/// <summary>
/// Persistence entity representing a stored workflow definition.
/// </summary>
internal sealed class WorkflowDefinitionEntity
{
    /// <summary>
    /// Gets or sets the unique workflow identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the current workflow name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the normalized uppercase workflow name used to enforce uniqueness.
    /// </summary>
    public string NormalizedName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the current workflow description.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the persisted lifecycle status value.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets the current latest revision number.
    /// </summary>
    public int CurrentRevisionNumber { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last-updated timestamp.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the navigation collection of immutable workflow revisions.
    /// </summary>
    public List<WorkflowRevisionEntity> Revisions { get; set; } = [];
}
