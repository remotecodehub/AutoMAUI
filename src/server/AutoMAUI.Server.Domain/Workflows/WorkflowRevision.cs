namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents an immutable point-in-time snapshot of a workflow definition.
/// </summary>
public sealed class WorkflowRevision
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowRevision"/> class.
    /// </summary>
    /// <param name="id">The unique revision identifier.</param>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="revisionNumber">The positive, monotonically increasing revision number.</param>
    /// <param name="name">The workflow name captured in this revision.</param>
    /// <param name="description">The workflow description captured in this revision.</param>
    /// <param name="steps">The immutable declarative steps captured in this revision.</param>
    /// <param name="createdAtUtc">The UTC timestamp when the revision was created.</param>
    internal WorkflowRevision(
        WorkflowRevisionId id,
        WorkflowId workflowId,
        int revisionNumber,
        string name,
        string description,
        IReadOnlyList<WorkflowStep> steps,
        DateTimeOffset createdAtUtc)
    {
        if (id.IsEmpty)
        {
            throw new WorkflowDomainException("Workflow revision identifier cannot be empty.");
        }

        if (workflowId.IsEmpty)
        {
            throw new WorkflowDomainException("Owning workflow identifier cannot be empty.");
        }

        if (revisionNumber < 1)
        {
            throw new WorkflowDomainException("Revision number must be greater than or equal to 1.");
        }

        Id = id;
        WorkflowId = workflowId;
        RevisionNumber = revisionNumber;
        Name = name.Trim();
        Description = description.Trim();
        Steps = steps.ToArray();
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>
    /// Gets the unique revision identifier.
    /// </summary>
    public WorkflowRevisionId Id { get; }

    /// <summary>
    /// Gets the identifier of the owning workflow definition.
    /// </summary>
    public WorkflowId WorkflowId { get; }

    /// <summary>
    /// Gets the 1-based monotonically increasing revision number.
    /// </summary>
    public int RevisionNumber { get; }

    /// <summary>
    /// Gets the workflow name captured in this revision.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the workflow description captured in this revision.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the immutable declarative steps captured in this revision.
    /// </summary>
    public IReadOnlyList<WorkflowStep> Steps { get; }

    /// <summary>
    /// Gets the UTC timestamp when this revision was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Rehydrates a persisted <see cref="WorkflowRevision"/> instance.
    /// </summary>
    /// <param name="id">The revision identifier.</param>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="revisionNumber">The revision number.</param>
    /// <param name="name">The workflow name.</param>
    /// <param name="description">The workflow description.</param>
    /// <param name="steps">The persisted workflow steps.</param>
    /// <param name="createdAtUtc">The UTC creation timestamp.</param>
    /// <returns>The rehydrated <see cref="WorkflowRevision"/>.</returns>
    public static WorkflowRevision Rehydrate(
        WorkflowRevisionId id,
        WorkflowId workflowId,
        int revisionNumber,
        string name,
        string description,
        IReadOnlyList<WorkflowStep> steps,
        DateTimeOffset createdAtUtc)
    {
        return new WorkflowRevision(
            id,
            workflowId,
            revisionNumber,
            name,
            description,
            steps,
            createdAtUtc);
    }
}
