namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents a tracked workflow execution record correlated with a specific workflow revision.
/// </summary>
public sealed class WorkflowExecutionRecord
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowExecutionRecord"/> class.
    /// </summary>
    /// <param name="id">The execution record identifier.</param>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="workflowRevisionId">The specific revision identifier executed.</param>
    /// <param name="revisionNumber">The revision number executed.</param>
    /// <param name="status">The execution lifecycle status.</param>
    /// <param name="createdAtUtc">The UTC timestamp when the execution record was created.</param>
    /// <param name="startedAtUtc">The optional UTC timestamp when execution started.</param>
    /// <param name="completedAtUtc">The optional UTC timestamp when execution completed.</param>
    /// <param name="failureMessage">An optional safe failure summary.</param>
    private WorkflowExecutionRecord(
        WorkflowExecutionId id,
        WorkflowId workflowId,
        WorkflowRevisionId workflowRevisionId,
        int revisionNumber,
        WorkflowExecutionStatus status,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset? completedAtUtc,
        string? failureMessage)
    {
        if (id.IsEmpty)
        {
            throw new WorkflowDomainException("Workflow execution identifier cannot be empty.");
        }

        if (workflowId.IsEmpty)
        {
            throw new WorkflowDomainException("Workflow identifier cannot be empty.");
        }

        if (workflowRevisionId.IsEmpty)
        {
            throw new WorkflowDomainException("Workflow revision identifier cannot be empty.");
        }

        if (revisionNumber < 1)
        {
            throw new WorkflowDomainException("Revision number must be greater than or equal to 1.");
        }

        Id = id;
        WorkflowId = workflowId;
        WorkflowRevisionId = workflowRevisionId;
        RevisionNumber = revisionNumber;
        Status = status;
        CreatedAtUtc = createdAtUtc;
        StartedAtUtc = startedAtUtc;
        CompletedAtUtc = completedAtUtc;
        FailureMessage = failureMessage;
    }

    /// <summary>
    /// Gets the unique execution identifier.
    /// </summary>
    public WorkflowExecutionId Id { get; }

    /// <summary>
    /// Gets the identifier of the owning workflow definition.
    /// </summary>
    public WorkflowId WorkflowId { get; }

    /// <summary>
    /// Gets the identifier of the immutable workflow revision associated with this execution.
    /// </summary>
    public WorkflowRevisionId WorkflowRevisionId { get; }

    /// <summary>
    /// Gets the revision number associated with this execution.
    /// </summary>
    public int RevisionNumber { get; }

    /// <summary>
    /// Gets the current status of the execution record.
    /// </summary>
    public WorkflowExecutionStatus Status { get; }

    /// <summary>
    /// Gets the UTC timestamp when the execution record was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when execution started, if applicable.
    /// </summary>
    public DateTimeOffset? StartedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when execution finished, if applicable.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; }

    /// <summary>
    /// Gets the optional safe failure diagnostic message.
    /// </summary>
    public string? FailureMessage { get; }

    /// <summary>
    /// Creates a new pending execution record correlated with the specified revision.
    /// </summary>
    /// <param name="revision">The immutable workflow revision to associate with the execution.</param>
    /// <param name="utcNow">The current UTC timestamp.</param>
    /// <returns>A newly created pending <see cref="WorkflowExecutionRecord"/>.</returns>
    public static WorkflowExecutionRecord CreatePending(WorkflowRevision revision, DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(revision);

        return new WorkflowExecutionRecord(
            WorkflowExecutionId.New(),
            revision.WorkflowId,
            revision.Id,
            revision.RevisionNumber,
            WorkflowExecutionStatus.Pending,
            utcNow,
            startedAtUtc: null,
            completedAtUtc: null,
            failureMessage: null);
    }

    /// <summary>
    /// Rehydrates a persisted <see cref="WorkflowExecutionRecord"/> instance.
    /// </summary>
    /// <param name="id">The execution identifier.</param>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="workflowRevisionId">The revision identifier.</param>
    /// <param name="revisionNumber">The revision number.</param>
    /// <param name="status">The execution status.</param>
    /// <param name="createdAtUtc">The UTC creation timestamp.</param>
    /// <param name="startedAtUtc">The optional UTC start timestamp.</param>
    /// <param name="completedAtUtc">The optional UTC completion timestamp.</param>
    /// <param name="failureMessage">An optional safe failure message.</param>
    /// <returns>The rehydrated <see cref="WorkflowExecutionRecord"/>.</returns>
    public static WorkflowExecutionRecord Rehydrate(
        WorkflowExecutionId id,
        WorkflowId workflowId,
        WorkflowRevisionId workflowRevisionId,
        int revisionNumber,
        WorkflowExecutionStatus status,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset? completedAtUtc,
        string? failureMessage)
    {
        return new WorkflowExecutionRecord(
            id,
            workflowId,
            workflowRevisionId,
            revisionNumber,
            status,
            createdAtUtc,
            startedAtUtc,
            completedAtUtc,
            failureMessage);
    }
}
