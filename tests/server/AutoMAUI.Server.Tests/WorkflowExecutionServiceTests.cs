using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies application execution orchestration in <see cref="WorkflowExecutionService"/> using fakes.
/// </summary>
public sealed class WorkflowExecutionServiceTests
{
    /// <summary>
    /// Ensures inactive (Draft or Archived) workflows cannot be executed and return a conflict outcome.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task StartLatestAsync_WhenWorkflowIsDraft_ReturnsConflict()
    {
        var workflowRepository = new FakeWorkflowRepository();
        var executionRepository = new FakeWorkflowExecutionRepository();
        var runtime = new FakeWorkflowExecutionRuntime();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

        var workflow = WorkflowDefinition.Create(
            "Draft Flow",
            null,
            [new WorkflowStep("step-1", "core.noop", "No-op")],
            clock.GetUtcNow());
        await workflowRepository.AddAsync(workflow);

        var service = new WorkflowExecutionService(
            workflowRepository,
            executionRepository,
            new DefaultActivityCatalog(),
            runtime,
            clock);

        var result = await service.StartLatestAsync(workflow.Id.Value);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Conflict, result.ErrorKind);
    }

    /// <summary>
    /// Ensures unsupported or unimplemented activities fail validation before creating an execution record.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task StartLatestAsync_WithUnsupportedAndUnimplementedActivities_ReturnsValidationFailed()
    {
        var workflowRepository = new FakeWorkflowRepository();
        var executionRepository = new FakeWorkflowExecutionRepository();
        var runtime = new FakeWorkflowExecutionRuntime();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

        var workflow = CreateActiveWorkflow(
            "Unsupported Activities",
            [
                new WorkflowStep("step-1", "unknown.action", "Unknown"),
                new WorkflowStep("step-2", "workflow.subflow", "Planned subflow")
            ],
            clock.GetUtcNow());
        await workflowRepository.AddAsync(workflow);

        var service = new WorkflowExecutionService(
            workflowRepository,
            executionRepository,
            new DefaultActivityCatalog(),
            runtime,
            clock);

        var result = await service.StartLatestAsync(workflow.Id.Value);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Validation, result.ErrorKind);
        Assert.Contains(result.ValidationErrors, static error => error.Code == "workflow.activity.unsupported");
        Assert.Contains(result.ValidationErrors, static error => error.Code == "workflow.activity.not_implemented");
        Assert.Empty(await executionRepository.ListByWorkflowIdAsync(workflow.Id));
    }

    /// <summary>
    /// Ensures starting a specific revision executes and correlates with that exact immutable revision.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task StartRevisionAsync_BindsExecutionToExactImmutableRevision()
    {
        var workflowRepository = new FakeWorkflowRepository();
        var executionRepository = new FakeWorkflowExecutionRepository();
        var runtime = new FakeWorkflowExecutionRuntime();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

        var workflow = WorkflowDefinition.Create(
            "Versioned Flow",
            "v1",
            [new WorkflowStep("step-1", "core.noop", "Initial")],
            clock.GetUtcNow());
        var revision1Id = workflow.LatestRevision.Id;

        clock.Advance(TimeSpan.FromMinutes(1));
        workflow.CreateRevision(
            "Versioned Flow",
            "v2",
            [new WorkflowStep("step-1", "core.log", "Log", new Dictionary<string, string> { ["message"] = "Hello" })],
            clock.GetUtcNow(),
            WorkflowStatus.Active);

        await workflowRepository.AddAsync(workflow);

        WorkflowRevision? executedRevision = null;
        runtime.Handler = (execution, revision, _) =>
        {
            executedRevision = revision;
            return Task.FromResult(new WorkflowRuntimeExecutionOutcome(
                WorkflowExecutionStatus.Completed,
                "elsa-rev1",
                clock.GetUtcNow(),
                clock.GetUtcNow().AddSeconds(1),
                null));
        };

        var service = new WorkflowExecutionService(
            workflowRepository,
            executionRepository,
            new DefaultActivityCatalog(),
            runtime,
            clock);

        var result = await service.StartRevisionAsync(workflow.Id.Value, revision1Id.Value);

        Assert.True(result.IsSuccess);
        Assert.NotNull(executedRevision);
        Assert.Equal(1, executedRevision.RevisionNumber);
        Assert.Equal(revision1Id, result.Value!.WorkflowRevisionId);
        Assert.Equal(1, result.Value.RevisionNumber);
        Assert.Equal(WorkflowExecutionStatus.Completed, result.Value.Status);
    }

    /// <summary>
    /// Ensures a runtime startup exception persists a Failed execution record and returns RuntimeFailure.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task StartLatestAsync_WhenRuntimeThrows_PersistsFailedRecordAndReturnsRuntimeFailure()
    {
        var workflowRepository = new FakeWorkflowRepository();
        var executionRepository = new FakeWorkflowExecutionRepository();
        var runtime = new FakeWorkflowExecutionRuntime
        {
            Handler = static (_, _, _) => throw new InvalidOperationException("Simulated runtime crash")
        };
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

        var workflow = CreateActiveWorkflow(
            "Runtime Crash Flow",
            [new WorkflowStep("step-1", "core.noop", "No-op")],
            clock.GetUtcNow());
        await workflowRepository.AddAsync(workflow);

        var service = new WorkflowExecutionService(
            workflowRepository,
            executionRepository,
            new DefaultActivityCatalog(),
            runtime,
            clock);

        var result = await service.StartLatestAsync(workflow.Id.Value);

        Assert.False(result.IsSuccess);
        Assert.Equal(ApplicationErrorKind.RuntimeFailure, result.ErrorKind);

        var persisted = await executionRepository.ListByWorkflowIdAsync(workflow.Id);
        Assert.Single(persisted);
        Assert.Equal(WorkflowExecutionStatus.Failed, persisted[0].Status);
        Assert.False(string.IsNullOrWhiteSpace(persisted[0].FailureMessage));
        Assert.DoesNotContain("Simulated runtime crash", persisted[0].FailureMessage!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Ensures canceling an active execution signals the runtime and reconciles the record to Canceled, while canceling a terminal execution returns Conflict.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CancelAsync_CancelsPendingExecutionAndRejectsTerminalExecution()
    {
        var workflowRepository = new FakeWorkflowRepository();
        var executionRepository = new FakeWorkflowExecutionRepository();
        var runtime = new FakeWorkflowExecutionRuntime();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

        var workflow = CreateActiveWorkflow(
            "Cancelable Flow",
            [new WorkflowStep("step-1", "core.noop", "No-op")],
            clock.GetUtcNow());
        await workflowRepository.AddAsync(workflow);

        var pending = WorkflowExecutionRecord.CreatePending(workflow.LatestRevision, clock.GetUtcNow());
        await executionRepository.AddAsync(pending);

        var service = new WorkflowExecutionService(
            workflowRepository,
            executionRepository,
            new DefaultActivityCatalog(),
            runtime,
            clock);

        var cancelResult = await service.CancelAsync(pending.Id.Value);
        Assert.True(cancelResult.IsSuccess);
        Assert.Equal(WorkflowExecutionStatus.Canceled, cancelResult.Value!.Status);
        Assert.Contains(pending.Id, runtime.CanceledExecutionIds);

        var secondCancel = await service.CancelAsync(pending.Id.Value);
        Assert.False(secondCancel.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Conflict, secondCancel.ErrorKind);
    }

    /// <summary>
    /// Ensures missing workflow and execution identifiers return NotFound outcomes.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task MissingIdentifiers_ReturnNotFound()
    {
        var service = new WorkflowExecutionService(
            new FakeWorkflowRepository(),
            new FakeWorkflowExecutionRepository(),
            new DefaultActivityCatalog(),
            new FakeWorkflowExecutionRuntime(),
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero)));

        var missingId = Guid.NewGuid();
        Assert.Equal(ApplicationErrorKind.NotFound, (await service.StartLatestAsync(missingId)).ErrorKind);
        Assert.Equal(ApplicationErrorKind.NotFound, (await service.GetByIdAsync(missingId)).ErrorKind);
        Assert.Equal(ApplicationErrorKind.NotFound, (await service.ListByWorkflowIdAsync(missingId)).ErrorKind);
        Assert.Equal(ApplicationErrorKind.NotFound, (await service.CancelAsync(missingId)).ErrorKind);
    }

    /// <summary>
    /// Creates an active workflow definition with the specified steps for test setup.
    /// </summary>
    /// <param name="name">The workflow name.</param>
    /// <param name="steps">The workflow steps.</param>
    /// <param name="now">The timestamp to use.</param>
    /// <returns>An active <see cref="WorkflowDefinition"/>.</returns>
    private static WorkflowDefinition CreateActiveWorkflow(
        string name,
        IReadOnlyList<WorkflowStep> steps,
        DateTimeOffset now)
    {
        var workflow = WorkflowDefinition.Create(name, null, steps, now);
        workflow.CreateRevision(name, "Activated", steps, now.AddSeconds(1), WorkflowStatus.Active);
        return workflow;
    }
}
