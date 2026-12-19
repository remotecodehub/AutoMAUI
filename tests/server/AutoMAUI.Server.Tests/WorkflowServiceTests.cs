using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;
using Xunit;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Verifies application use cases in <see cref="WorkflowService"/> using an in-memory fake repository.
/// </summary>
public sealed class WorkflowServiceTests
{
    /// <summary>
    /// Ensures creating a workflow succeeds and persists revision 1.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CreateAsync_WithValidCommand_ReturnsCreatedWorkflow()
    {
        var service = CreateService(out _);
        var command = new CreateWorkflowCommand(
            "Invoice Sync",
            "Synchronizes invoice metadata",
            [new WorkflowStepInput("step-1", "delay", "Wait", null)]);

        var result = await service.CreateAsync(command);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("Invoice Sync", result.Value.Name);
        Assert.Equal(1, result.Value.CurrentRevisionNumber);
    }

    /// <summary>
    /// Ensures creating a workflow with a duplicate name (case-insensitive) returns a conflict result.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task CreateAsync_WithDuplicateName_ReturnsConflict()
    {
        var service = CreateService(out _);
        var step = new WorkflowStepInput("step-1", "delay", "Wait", null);

        await service.CreateAsync(new CreateWorkflowCommand("Nightly Job", null, [step]));
        var duplicateResult = await service.CreateAsync(new CreateWorkflowCommand("nightly job", null, [step]));

        Assert.False(duplicateResult.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Conflict, duplicateResult.ErrorKind);
    }

    /// <summary>
    /// Ensures updating a workflow creates a new revision and preserves revision history.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task UpdateAsync_AppendsNewRevisionAndReturnsHistory()
    {
        var service = CreateService(out var clock);
        var created = await service.CreateAsync(new CreateWorkflowCommand(
            "Pipeline",
            "v1",
            [new WorkflowStepInput("step-1", "delay", "Initial", null)]));

        clock.Advance(TimeSpan.FromMinutes(2));

        var updated = await service.UpdateAsync(new UpdateWorkflowCommand(
            created.Value!.Id.Value,
            "Pipeline",
            "v2",
            WorkflowStatus.Active,
            [
                new WorkflowStepInput("step-1", "delay", "Initial", null),
                new WorkflowStepInput("step-2", "transform", "Format", null)
            ],
            ExpectedRevisionNumber: 1));

        Assert.True(updated.IsSuccess);
        Assert.Equal(2, updated.Value!.CurrentRevisionNumber);
        Assert.Equal(WorkflowStatus.Active, updated.Value.Status);

        var revisionsResult = await service.GetRevisionsAsync(created.Value.Id.Value);
        Assert.True(revisionsResult.IsSuccess);
        Assert.Equal(2, revisionsResult.Value!.Count);
        Assert.Equal("v1", revisionsResult.Value[0].Description);
        Assert.Equal("v2", revisionsResult.Value[1].Description);
    }

    /// <summary>
    /// Ensures updating with a stale expected revision number returns a conflict result.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task UpdateAsync_WithStaleExpectedRevisionNumber_ReturnsConflict()
    {
        var service = CreateService(out _);
        var step = new WorkflowStepInput("step-1", "delay", "Initial", null);
        var created = await service.CreateAsync(new CreateWorkflowCommand("Concurrent Flow", null, [step]));

        var result = await service.UpdateAsync(new UpdateWorkflowCommand(
            created.Value!.Id.Value,
            "Concurrent Flow",
            "Attempt",
            null,
            [step],
            ExpectedRevisionNumber: 5));

        Assert.False(result.IsSuccess);
        Assert.Equal(ApplicationErrorKind.Conflict, result.ErrorKind);
    }

    /// <summary>
    /// Ensures retrieving or updating a non-existent workflow returns a not-found result.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task MissingWorkflow_ReturnsNotFoundForGetUpdateAndRevisions()
    {
        var service = CreateService(out _);
        var missingId = Guid.NewGuid();

        var getResult = await service.GetByIdAsync(missingId);
        var revisionsResult = await service.GetRevisionsAsync(missingId);
        var updateResult = await service.UpdateAsync(new UpdateWorkflowCommand(
            missingId,
            "Missing",
            null,
            null,
            [new WorkflowStepInput("step-1", "delay", "Wait", null)]));

        Assert.Equal(ApplicationErrorKind.NotFound, getResult.ErrorKind);
        Assert.Equal(ApplicationErrorKind.NotFound, revisionsResult.ErrorKind);
        Assert.Equal(ApplicationErrorKind.NotFound, updateResult.ErrorKind);
    }

    /// <summary>
    /// Ensures validation rejects invalid commands without touching persistence.
    /// </summary>
    [Fact]
    public void Validate_WithInvalidCommand_ReturnsValidationErrors()
    {
        var service = CreateService(out _);

        var validation = service.Validate(new ValidateWorkflowCommand("", null, []));

        Assert.False(validation.IsValid);
        Assert.Contains(validation.Errors, static error => error.Code == "workflow.name.required");
        Assert.Contains(validation.Errors, static error => error.Code == "workflow.steps.required");
    }

    /// <summary>
    /// Creates a <see cref="WorkflowService"/> backed by an in-memory fake repository and clock.
    /// </summary>
    /// <param name="clock">Outputs the controllable fake clock.</param>
    /// <returns>A configured <see cref="WorkflowService"/> instance.</returns>
    private static WorkflowService CreateService(out FakeTimeProvider clock)
    {
        clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        return new WorkflowService(new FakeWorkflowRepository(), clock);
    }
}
