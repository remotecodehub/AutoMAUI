using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response payload representing a persisted workflow execution record.
/// </summary>
/// <param name="Id">The execution identifier.</param>
/// <param name="WorkflowId">The owning workflow definition identifier.</param>
/// <param name="WorkflowRevisionId">The immutable workflow revision identifier executed.</param>
/// <param name="RevisionNumber">The revision number executed.</param>
/// <param name="Status">The current execution status.</param>
/// <param name="RuntimeInstanceId">The optional runtime correlation identifier.</param>
/// <param name="CreatedAtUtc">The UTC timestamp when the execution was created.</param>
/// <param name="StartedAtUtc">The optional UTC timestamp when execution started.</param>
/// <param name="CompletedAtUtc">The optional UTC timestamp when execution finished.</param>
/// <param name="FailureMessage">An optional safe failure summary.</param>
/// <param name="Outputs">Bounded safe execution outputs and activity metadata.</param>
public sealed record WorkflowExecutionResponse(
    Guid Id,
    Guid WorkflowId,
    Guid WorkflowRevisionId,
    int RevisionNumber,
    WorkflowExecutionStatus Status,
    string? RuntimeInstanceId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? FailureMessage,
    IReadOnlyDictionary<string, string> Outputs);
