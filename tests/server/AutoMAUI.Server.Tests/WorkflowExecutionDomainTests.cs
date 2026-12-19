using AutoMAUI.Server.Domain.Workflows;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies domain lifecycle transitions and invariants on <see cref="WorkflowExecutionRecord"/>.
/// </summary>
public sealed class WorkflowExecutionDomainTests
{
    /// <summary>
    /// Ensures a pending execution transitions cleanly through Running to Completed with correlation ID and timestamps.
    /// </summary>
    [Fact]
    public void Lifecycle_PendingToRunningToCompleted_UpdatesStateAndTimestamps()
    {
        var t0 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var workflow = WorkflowDefinition.Create(
            "Execution Lifecycle",
            null,
            [new WorkflowStep("step-1", "core.noop", "No-op")],
            t0);

        var record = WorkflowExecutionRecord.CreatePending(workflow.LatestRevision, t0);
        Assert.False(record.IsTerminal);

        record.MarkRunning("elsa-123", t0.AddSeconds(1));
        Assert.Equal(WorkflowExecutionStatus.Running, record.Status);
        Assert.Equal("elsa-123", record.RuntimeInstanceId);
        Assert.Equal(t0.AddSeconds(1), record.StartedAtUtc);

        record.MarkCompleted("elsa-123", t0.AddSeconds(1), t0.AddSeconds(3));
        Assert.Equal(WorkflowExecutionStatus.Completed, record.Status);
        Assert.True(record.IsTerminal);
        Assert.Equal(t0.AddSeconds(3), record.CompletedAtUtc);
        Assert.Null(record.FailureMessage);
    }

    /// <summary>
    /// Ensures terminal executions reject further state transitions.
    /// </summary>
    [Fact]
    public void TerminalExecution_RejectsFurtherTransitions()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var workflow = WorkflowDefinition.Create(
            "Terminal Guard",
            null,
            [new WorkflowStep("step-1", "core.noop", "No-op")],
            now);

        var record = WorkflowExecutionRecord.CreatePending(workflow.LatestRevision, now);
        record.MarkCanceled("elsa-cancel", now, now.AddSeconds(1));

        Assert.True(record.IsTerminal);
        Assert.Throws<WorkflowDomainException>(() => record.MarkCompleted("elsa-cancel", now, now.AddSeconds(2)));
        Assert.Throws<WorkflowDomainException>(() => record.MarkFailed("Late error", "elsa-cancel", now, now.AddSeconds(2)));
        Assert.Throws<WorkflowDomainException>(() => record.MarkRunning("elsa-cancel", now.AddSeconds(2)));
    }
}
