using AutoMAUI.Server.Domain.Workflows;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies domain invariants for workflow definitions, immutable revisions, and execution records.
/// </summary>
public sealed class WorkflowDomainTests
{
    /// <summary>
    /// Ensures creating a valid workflow initializes revision 1 with Draft status and trimmed fields.
    /// </summary>
    [Fact]
    public void Create_WithValidDefinition_CreatesDraftWorkflowWithRevisionOne()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var steps = new[]
        {
            new WorkflowStep("step-1", "delay", "Wait briefly", new Dictionary<string, string> { ["seconds"] = "5" })
        };

        var workflow = WorkflowDefinition.Create("  Daily Sync  ", "  Runs daily  ", steps, now);

        Assert.False(workflow.Id.IsEmpty);
        Assert.Equal("Daily Sync", workflow.Name);
        Assert.Equal("Runs daily", workflow.Description);
        Assert.Equal(WorkflowStatus.Draft, workflow.Status);
        Assert.Equal(1, workflow.CurrentRevisionNumber);
        Assert.Single(workflow.Revisions);
        Assert.Equal(1, workflow.LatestRevision.RevisionNumber);
        Assert.Equal(now, workflow.CreatedAtUtc);
        Assert.Equal(now, workflow.UpdatedAtUtc);
    }

    /// <summary>
    /// Ensures creating a new revision preserves previous revisions immutably and increments revision numbering.
    /// </summary>
    [Fact]
    public void CreateRevision_AppendsImmutableRevisionWithoutMutatingHistory()
    {
        var t1 = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddMinutes(5);

        var workflow = WorkflowDefinition.Create(
            "Order Flow",
            "Initial version",
            [new WorkflowStep("step-1", "delay", "Pause")],
            t1);

        var revision2 = workflow.CreateRevision(
            "Order Flow v2",
            "Updated version",
            [
                new WorkflowStep("step-1", "delay", "Pause"),
                new WorkflowStep("step-2", "http.request", "Notify")
            ],
            t2,
            WorkflowStatus.Active);

        Assert.Equal(2, workflow.CurrentRevisionNumber);
        Assert.Equal(WorkflowStatus.Active, workflow.Status);
        Assert.Equal(2, workflow.Revisions.Count);
        Assert.Equal("Order Flow", workflow.Revisions[0].Name);
        Assert.Single(workflow.Revisions[0].Steps);
        Assert.Equal(2, revision2.RevisionNumber);
        Assert.Equal("Order Flow v2", revision2.Name);
        Assert.Equal(2, revision2.Steps.Count);
        Assert.Equal(t1, workflow.CreatedAtUtc);
        Assert.Equal(t2, workflow.UpdatedAtUtc);
    }

    /// <summary>
    /// Ensures invalid workflow definitions report structured domain validation errors.
    /// </summary>
    [Fact]
    public void ValidateDefinition_WithInvalidFieldsAndDuplicateStepIds_ReturnsErrors()
    {
        var steps = new[]
        {
            new WorkflowStep("dup-step", "invalid activity!", "", null),
            new WorkflowStep("DUP-STEP", "delay", "Second step", null)
        };

        var result = WorkflowDomainValidator.ValidateDefinition("   ", new string('a', 1001), steps);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, static error => error.Code == "workflow.name.required");
        Assert.Contains(result.Errors, static error => error.Code == "workflow.description.too_long");
        Assert.Contains(result.Errors, static error => error.Code == "workflow.step.activity_type.invalid");
        Assert.Contains(result.Errors, static error => error.Code == "workflow.step.name.required");
        Assert.Contains(result.Errors, static error => error.Code == "workflow.step.id.duplicate");
    }

    /// <summary>
    /// Ensures creating a workflow with empty steps throws a <see cref="WorkflowDomainException"/>.
    /// </summary>
    [Fact]
    public void Create_WithNoSteps_ThrowsWorkflowDomainException()
    {
        var exception = Assert.Throws<WorkflowDomainException>(() =>
            WorkflowDefinition.Create("Empty Flow", null, [], DateTimeOffset.UtcNow));

        Assert.Contains(exception.Errors, static error => error.Code == "workflow.steps.required");
    }

    /// <summary>
    /// Ensures a pending execution record correlates directly with a specific workflow revision.
    /// </summary>
    [Fact]
    public void WorkflowExecutionRecord_CreatePending_CorrelatesWithRevision()
    {
        var now = new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
        var workflow = WorkflowDefinition.Create(
            "Tracked Flow",
            "Execution tracking test",
            [new WorkflowStep("step-1", "delay", "Wait")],
            now);

        var execution = WorkflowExecutionRecord.CreatePending(workflow.LatestRevision, now);

        Assert.False(execution.Id.IsEmpty);
        Assert.Equal(workflow.Id, execution.WorkflowId);
        Assert.Equal(workflow.LatestRevision.Id, execution.WorkflowRevisionId);
        Assert.Equal(1, execution.RevisionNumber);
        Assert.Equal(WorkflowExecutionStatus.Pending, execution.Status);
        Assert.Equal(now, execution.CreatedAtUtc);
        Assert.Null(execution.StartedAtUtc);
        Assert.Null(execution.CompletedAtUtc);
    }
}
