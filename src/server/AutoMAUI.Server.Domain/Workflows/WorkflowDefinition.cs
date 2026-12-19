namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents a managed workflow definition aggregate whose content evolves through immutable revisions.
/// </summary>
public sealed class WorkflowDefinition
{
    /// <summary>
    /// Internal ordered list of revisions belonging to this workflow.
    /// </summary>
    private readonly List<WorkflowRevision> _revisions;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowDefinition"/> class.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="name">The current workflow name.</param>
    /// <param name="description">The current workflow description.</param>
    /// <param name="status">The current lifecycle status.</param>
    /// <param name="currentRevisionNumber">The current latest revision number.</param>
    /// <param name="createdAtUtc">The UTC creation timestamp.</param>
    /// <param name="updatedAtUtc">The UTC last-updated timestamp.</param>
    /// <param name="revisions">The ordered immutable revisions.</param>
    private WorkflowDefinition(
        WorkflowId id,
        string name,
        string description,
        WorkflowStatus status,
        int currentRevisionNumber,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        IEnumerable<WorkflowRevision> revisions)
    {
        Id = id;
        Name = name;
        Description = description;
        Status = status;
        CurrentRevisionNumber = currentRevisionNumber;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        _revisions = revisions.OrderBy(static revision => revision.RevisionNumber).ToList();
    }

    /// <summary>
    /// Gets the unique workflow identifier.
    /// </summary>
    public WorkflowId Id { get; }

    /// <summary>
    /// Gets the current workflow name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the current workflow description.
    /// </summary>
    public string Description { get; private set; }

    /// <summary>
    /// Gets the current lifecycle status of the workflow.
    /// </summary>
    public WorkflowStatus Status { get; private set; }

    /// <summary>
    /// Gets the revision number of the latest revision.
    /// </summary>
    public int CurrentRevisionNumber { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the workflow was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when the workflow was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Gets the immutable revision history ordered ascending by revision number.
    /// </summary>
    public IReadOnlyList<WorkflowRevision> Revisions => _revisions.AsReadOnly();

    /// <summary>
    /// Gets the latest revision for this workflow.
    /// </summary>
    public WorkflowRevision LatestRevision => _revisions[^1];

    /// <summary>
    /// Creates a new workflow definition with its initial immutable revision (revision 1).
    /// </summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="description">The optional workflow description.</param>
    /// <param name="steps">The declarative steps for revision 1.</param>
    /// <param name="utcNow">The current UTC timestamp.</param>
    /// <returns>A newly created <see cref="WorkflowDefinition"/>.</returns>
    public static WorkflowDefinition Create(
        string name,
        string? description,
        IReadOnlyList<WorkflowStep> steps,
        DateTimeOffset utcNow)
    {
        var validation = WorkflowDomainValidator.ValidateDefinition(name, description, steps);
        if (!validation.IsValid)
        {
            throw new WorkflowDomainException("Workflow definition failed validation.", validation.Errors);
        }

        var id = WorkflowId.New();
        var trimmedName = name.Trim();
        var trimmedDescription = (description ?? string.Empty).Trim();

        var initialRevision = new WorkflowRevision(
            WorkflowRevisionId.New(),
            id,
            1,
            trimmedName,
            trimmedDescription,
            steps,
            utcNow);

        return new WorkflowDefinition(
            id,
            trimmedName,
            trimmedDescription,
            WorkflowStatus.Draft,
            1,
            utcNow,
            utcNow,
            [initialRevision]);
    }

    /// <summary>
    /// Rehydrates a persisted <see cref="WorkflowDefinition"/> aggregate from storage.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="name">The current workflow name.</param>
    /// <param name="description">The current workflow description.</param>
    /// <param name="status">The current lifecycle status.</param>
    /// <param name="currentRevisionNumber">The current revision number.</param>
    /// <param name="createdAtUtc">The UTC creation timestamp.</param>
    /// <param name="updatedAtUtc">The UTC last-updated timestamp.</param>
    /// <param name="revisions">The persisted revisions.</param>
    /// <returns>The rehydrated <see cref="WorkflowDefinition"/>.</returns>
    public static WorkflowDefinition Rehydrate(
        WorkflowId id,
        string name,
        string description,
        WorkflowStatus status,
        int currentRevisionNumber,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        IReadOnlyList<WorkflowRevision> revisions)
    {
        if (id.IsEmpty)
        {
            throw new WorkflowDomainException("Workflow identifier cannot be empty.");
        }

        if (revisions is null || revisions.Count == 0)
        {
            throw new WorkflowDomainException("A workflow definition must contain at least one revision.");
        }

        return new WorkflowDefinition(
            id,
            name.Trim(),
            description.Trim(),
            status,
            currentRevisionNumber,
            createdAtUtc,
            updatedAtUtc,
            revisions);
    }

    /// <summary>
    /// Updates the workflow by appending a new immutable revision without mutating historical revisions.
    /// </summary>
    /// <param name="name">The updated workflow name.</param>
    /// <param name="description">The updated workflow description.</param>
    /// <param name="steps">The updated declarative steps.</param>
    /// <param name="utcNow">The current UTC timestamp.</param>
    /// <param name="status">An optional updated lifecycle status.</param>
    /// <returns>The newly created <see cref="WorkflowRevision"/>.</returns>
    public WorkflowRevision CreateRevision(
        string name,
        string? description,
        IReadOnlyList<WorkflowStep> steps,
        DateTimeOffset utcNow,
        WorkflowStatus? status = null)
    {
        var validation = WorkflowDomainValidator.ValidateDefinition(name, description, steps);
        if (!validation.IsValid)
        {
            throw new WorkflowDomainException("Workflow revision failed validation.", validation.Errors);
        }

        var nextRevisionNumber = CurrentRevisionNumber + 1;
        var trimmedName = name.Trim();
        var trimmedDescription = (description ?? string.Empty).Trim();

        var revision = new WorkflowRevision(
            WorkflowRevisionId.New(),
            Id,
            nextRevisionNumber,
            trimmedName,
            trimmedDescription,
            steps,
            utcNow);

        _revisions.Add(revision);
        Name = trimmedName;
        Description = trimmedDescription;
        CurrentRevisionNumber = nextRevisionNumber;
        UpdatedAtUtc = utcNow;

        if (status.HasValue)
        {
            Status = status.Value;
        }

        return revision;
    }
}
