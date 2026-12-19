using System.Collections.ObjectModel;

namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents a tracked workflow execution record correlated with an immutable workflow revision.
/// </summary>
public sealed class WorkflowExecutionRecord
{
    /// <summary>
    /// Maximum allowed character length for a stored runtime correlation identifier.
    /// </summary>
    public const int MaxRuntimeInstanceIdLength = 128;

    /// <summary>
    /// Maximum allowed character length for a stored safe failure summary.
    /// </summary>
    public const int MaxFailureMessageLength = 2000;

    /// <summary>
    /// Maximum number of safe output entries persisted per execution record.
    /// </summary>
    public const int MaxOutputEntries = 100;

    /// <summary>
    /// Maximum character length for a single persisted output value.
    /// </summary>
    public const int MaxOutputValueLength = 4096;

    /// <summary>
    /// Backing store for safe persisted execution outputs.
    /// </summary>
    private Dictionary<string, string> _outputs;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowExecutionRecord"/> class.
    /// </summary>
    /// <param name="id">The execution record identifier.</param>
    /// <param name="workflowId">The owning workflow identifier.</param>
    /// <param name="workflowRevisionId">The specific revision identifier executed.</param>
    /// <param name="revisionNumber">The revision number executed.</param>
    /// <param name="status">The execution lifecycle status.</param>
    /// <param name="runtimeInstanceId">The optional runtime correlation identifier.</param>
    /// <param name="createdAtUtc">The UTC timestamp when the execution record was created.</param>
    /// <param name="startedAtUtc">The optional UTC timestamp when execution started.</param>
    /// <param name="completedAtUtc">The optional UTC timestamp when execution completed.</param>
    /// <param name="failureMessage">An optional safe failure summary.</param>
    /// <param name="outputs">Optional safe execution output metadata and transform values.</param>
    private WorkflowExecutionRecord(
        WorkflowExecutionId id,
        WorkflowId workflowId,
        WorkflowRevisionId workflowRevisionId,
        int revisionNumber,
        WorkflowExecutionStatus status,
        string? runtimeInstanceId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset? completedAtUtc,
        string? failureMessage,
        IReadOnlyDictionary<string, string>? outputs)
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
        RuntimeInstanceId = NormalizeOptional(runtimeInstanceId, MaxRuntimeInstanceIdLength);
        CreatedAtUtc = createdAtUtc;
        StartedAtUtc = startedAtUtc;
        CompletedAtUtc = completedAtUtc;
        FailureMessage = NormalizeOptional(failureMessage, MaxFailureMessageLength);
        _outputs = NormalizeOutputs(outputs);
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
    public WorkflowExecutionStatus Status { get; private set; }

    /// <summary>
    /// Gets the optional runtime instance identifier correlating this record with the workflow engine.
    /// </summary>
    public string? RuntimeInstanceId { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the execution record was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>
    /// Gets the UTC timestamp when execution started, if applicable.
    /// </summary>
    public DateTimeOffset? StartedAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when execution finished, if applicable.
    /// </summary>
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>
    /// Gets the optional safe failure diagnostic message.
    /// </summary>
    public string? FailureMessage { get; private set; }

    /// <summary>
    /// Gets the bounded read-only dictionary of safe execution outputs and activity metadata.
    /// </summary>
    public IReadOnlyDictionary<string, string> Outputs => new ReadOnlyDictionary<string, string>(_outputs);

    /// <summary>
    /// Gets a value indicating whether the execution has reached a terminal state.
    /// </summary>
    public bool IsTerminal => Status is WorkflowExecutionStatus.Completed
        or WorkflowExecutionStatus.Failed
        or WorkflowExecutionStatus.Canceled;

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
            runtimeInstanceId: null,
            utcNow,
            startedAtUtc: null,
            completedAtUtc: null,
            failureMessage: null,
            outputs: null);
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
    /// <param name="runtimeInstanceId">An optional runtime instance correlation identifier.</param>
    /// <param name="outputs">Optional persisted safe execution outputs.</param>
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
        string? failureMessage,
        string? runtimeInstanceId = null,
        IReadOnlyDictionary<string, string>? outputs = null)
    {
        return new WorkflowExecutionRecord(
            id,
            workflowId,
            workflowRevisionId,
            revisionNumber,
            status,
            runtimeInstanceId,
            createdAtUtc,
            startedAtUtc,
            completedAtUtc,
            failureMessage,
            outputs);
    }

    /// <summary>
    /// Transitions the execution from <see cref="WorkflowExecutionStatus.Pending"/> to <see cref="WorkflowExecutionStatus.Running"/>.
    /// </summary>
    /// <param name="runtimeInstanceId">The optional runtime correlation identifier.</param>
    /// <param name="startedAtUtc">The UTC timestamp when execution began.</param>
    public void MarkRunning(string? runtimeInstanceId, DateTimeOffset startedAtUtc)
    {
        if (Status != WorkflowExecutionStatus.Pending)
        {
            throw new WorkflowDomainException($"Cannot mark execution as running from state '{Status}'.");
        }

        Status = WorkflowExecutionStatus.Running;
        StartedAtUtc = startedAtUtc;
        RuntimeInstanceId = NormalizeOptional(runtimeInstanceId, MaxRuntimeInstanceIdLength) ?? RuntimeInstanceId;
    }

    /// <summary>
    /// Transitions an active execution to <see cref="WorkflowExecutionStatus.Completed"/>.
    /// </summary>
    /// <param name="runtimeInstanceId">The optional runtime correlation identifier.</param>
    /// <param name="startedAtUtc">The optional UTC start timestamp if not already recorded.</param>
    /// <param name="completedAtUtc">The UTC timestamp when execution finished.</param>
    /// <param name="outputs">Optional safe execution outputs produced by completed activities.</param>
    public void MarkCompleted(
        string? runtimeInstanceId,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset completedAtUtc,
        IReadOnlyDictionary<string, string>? outputs = null)
    {
        EnsureNotTerminal(WorkflowExecutionStatus.Completed);

        Status = WorkflowExecutionStatus.Completed;
        StartedAtUtc ??= startedAtUtc ?? completedAtUtc;
        CompletedAtUtc = completedAtUtc;
        RuntimeInstanceId = NormalizeOptional(runtimeInstanceId, MaxRuntimeInstanceIdLength) ?? RuntimeInstanceId;
        FailureMessage = null;
        if (outputs is not null)
        {
            _outputs = NormalizeOutputs(outputs);
        }
    }

    /// <summary>
    /// Transitions an active execution to <see cref="WorkflowExecutionStatus.Failed"/> with a safe diagnostic message.
    /// </summary>
    /// <param name="failureMessage">A safe failure description.</param>
    /// <param name="runtimeInstanceId">The optional runtime correlation identifier.</param>
    /// <param name="startedAtUtc">The optional UTC start timestamp if not already recorded.</param>
    /// <param name="completedAtUtc">The UTC timestamp when failure occurred.</param>
    /// <param name="outputs">Optional safe execution outputs recorded prior to failure.</param>
    public void MarkFailed(
        string failureMessage,
        string? runtimeInstanceId,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset completedAtUtc,
        IReadOnlyDictionary<string, string>? outputs = null)
    {
        EnsureNotTerminal(WorkflowExecutionStatus.Failed);

        var normalizedMessage = NormalizeOptional(failureMessage, MaxFailureMessageLength)
            ?? "Workflow execution failed.";

        Status = WorkflowExecutionStatus.Failed;
        StartedAtUtc ??= startedAtUtc ?? completedAtUtc;
        CompletedAtUtc = completedAtUtc;
        RuntimeInstanceId = NormalizeOptional(runtimeInstanceId, MaxRuntimeInstanceIdLength) ?? RuntimeInstanceId;
        FailureMessage = normalizedMessage;
        if (outputs is not null)
        {
            _outputs = NormalizeOutputs(outputs);
        }
    }

    /// <summary>
    /// Transitions an active execution to <see cref="WorkflowExecutionStatus.Canceled"/>.
    /// </summary>
    /// <param name="runtimeInstanceId">The optional runtime correlation identifier.</param>
    /// <param name="startedAtUtc">The optional UTC start timestamp if not already recorded.</param>
    /// <param name="completedAtUtc">The UTC timestamp when cancellation completed.</param>
    public void MarkCanceled(
        string? runtimeInstanceId,
        DateTimeOffset? startedAtUtc,
        DateTimeOffset completedAtUtc)
    {
        EnsureNotTerminal(WorkflowExecutionStatus.Canceled);

        Status = WorkflowExecutionStatus.Canceled;
        StartedAtUtc ??= startedAtUtc;
        CompletedAtUtc = completedAtUtc;
        RuntimeInstanceId = NormalizeOptional(runtimeInstanceId, MaxRuntimeInstanceIdLength) ?? RuntimeInstanceId;
    }

    /// <summary>
    /// Ensures the execution has not already transitioned into a terminal state.
    /// </summary>
    /// <param name="targetStatus">The requested target status.</param>
    private void EnsureNotTerminal(WorkflowExecutionStatus targetStatus)
    {
        if (IsTerminal)
        {
            throw new WorkflowDomainException(
                $"Cannot transition execution from terminal state '{Status}' to '{targetStatus}'.");
        }
    }

    /// <summary>
    /// Trims and truncates an optional string value to the specified maximum length.
    /// </summary>
    /// <param name="value">The raw optional string.</param>
    /// <param name="maxLength">The maximum allowed length.</param>
    /// <returns>The normalized string, or <see langword="null"/> when empty or whitespace.</returns>
    private static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    /// <summary>
    /// Copies and bounds optional execution output entries to enforce safe storage limits.
    /// </summary>
    /// <param name="outputs">The raw output dictionary.</param>
    /// <returns>A bounded normalized dictionary.</returns>
    private static Dictionary<string, string> NormalizeOutputs(IReadOnlyDictionary<string, string>? outputs)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (outputs is null)
        {
            return result;
        }

        foreach (var (key, value) in outputs)
        {
            if (result.Count >= MaxOutputEntries)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var safeValue = value ?? string.Empty;
            if (safeValue.Length > MaxOutputValueLength)
            {
                safeValue = safeValue[..MaxOutputValueLength];
            }

            result[key.Trim()] = safeValue;
        }

        return result;
    }
}
