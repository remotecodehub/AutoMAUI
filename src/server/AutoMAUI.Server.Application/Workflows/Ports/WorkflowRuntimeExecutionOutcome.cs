using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Ports;

/// <summary>
/// Represents the runtime-agnostic outcome reported by the workflow execution engine.
/// </summary>
/// <param name="FinalStatus">The terminal status reached by the runtime execution.</param>
/// <param name="RuntimeInstanceId">The runtime correlation identifier assigned by the engine.</param>
/// <param name="StartedAtUtc">The UTC timestamp when runtime execution started.</param>
/// <param name="CompletedAtUtc">The UTC timestamp when runtime execution finished.</param>
/// <param name="SafeFailureMessage">An optional safe failure summary without sensitive internal details.</param>
/// <param name="Outputs">Optional safe execution outputs and activity metadata produced during the run.</param>
public sealed record WorkflowRuntimeExecutionOutcome(
    WorkflowExecutionStatus FinalStatus,
    string? RuntimeInstanceId,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? SafeFailureMessage,
    IReadOnlyDictionary<string, string>? Outputs = null);
