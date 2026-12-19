using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Application.Workflows.Ports;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows;

/// <summary>
/// Implements core workflow CRUD, immutable revision creation, and validation use cases.
/// </summary>
/// <param name="repository">The persistence port for workflow definitions.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
public sealed class WorkflowService(
    IWorkflowRepository repository,
    TimeProvider timeProvider) : IWorkflowService
{
    /// <summary>
    /// Validates and persists a new workflow definition with revision 1.
    /// </summary>
    /// <param name="command">The workflow creation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created workflow or failure details.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> CreateAsync(
        CreateWorkflowCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var steps = MapSteps(command.Steps);
        var validation = WorkflowDomainValidator.ValidateDefinition(command.Name, command.Description, steps);
        if (!validation.IsValid)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Workflow definition is invalid.",
                validation.Errors);
        }

        if (await repository.ExistsByNameAsync(command.Name, excludeId: null, cancellationToken))
        {
            return ApplicationResult<WorkflowDefinition>.Conflict(
                $"A workflow named '{command.Name.Trim()}' already exists.");
        }

        var workflow = WorkflowDefinition.Create(
            command.Name,
            command.Description,
            steps,
            timeProvider.GetUtcNow());

        try
        {
            await repository.AddAsync(workflow, cancellationToken);
        }
        catch (WorkflowConflictException exception)
        {
            return ApplicationResult<WorkflowDefinition>.Conflict(exception.Message);
        }

        return ApplicationResult<WorkflowDefinition>.Success(workflow);
    }

    /// <summary>
    /// Retrieves a workflow definition by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the workflow or not-found failure.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            return ApplicationResult<WorkflowDefinition>.NotFound("Workflow was not found.");
        }

        var workflow = await repository.GetByIdAsync(new WorkflowId(id), cancellationToken);
        return workflow is null
            ? ApplicationResult<WorkflowDefinition>.NotFound($"Workflow '{id}' was not found.")
            : ApplicationResult<WorkflowDefinition>.Success(workflow);
    }

    /// <summary>
    /// Lists all persisted workflow definitions.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A read-only list of workflow definitions.</returns>
    public Task<IReadOnlyList<WorkflowDefinition>> ListAsync(CancellationToken cancellationToken = default)
    {
        return repository.ListAsync(cancellationToken);
    }

    /// <summary>
    /// Updates a workflow definition by validating and appending a new immutable revision.
    /// </summary>
    /// <param name="command">The workflow update command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated workflow or failure details.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> UpdateAsync(
        UpdateWorkflowCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.WorkflowId == Guid.Empty)
        {
            return ApplicationResult<WorkflowDefinition>.NotFound("Workflow was not found.");
        }

        var steps = MapSteps(command.Steps);
        var validation = WorkflowDomainValidator.ValidateDefinition(command.Name, command.Description, steps);
        if (!validation.IsValid)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Workflow definition is invalid.",
                validation.Errors);
        }

        var workflowId = new WorkflowId(command.WorkflowId);
        var existing = await repository.GetByIdAsync(workflowId, cancellationToken);
        if (existing is null)
        {
            return ApplicationResult<WorkflowDefinition>.NotFound($"Workflow '{command.WorkflowId}' was not found.");
        }

        if (command.ExpectedRevisionNumber.HasValue &&
            command.ExpectedRevisionNumber.Value != existing.CurrentRevisionNumber)
        {
            return ApplicationResult<WorkflowDefinition>.Conflict(
                $"Workflow '{command.WorkflowId}' is at revision {existing.CurrentRevisionNumber}, not {command.ExpectedRevisionNumber.Value}.");
        }

        if (await repository.ExistsByNameAsync(command.Name, excludeId: workflowId, cancellationToken))
        {
            return ApplicationResult<WorkflowDefinition>.Conflict(
                $"A workflow named '{command.Name.Trim()}' already exists.");
        }

        var newRevision = existing.CreateRevision(
            command.Name,
            command.Description,
            steps,
            timeProvider.GetUtcNow(),
            command.Status);

        try
        {
            await repository.AddRevisionAsync(existing, newRevision, cancellationToken);
        }
        catch (WorkflowConflictException exception)
        {
            return ApplicationResult<WorkflowDefinition>.Conflict(exception.Message);
        }

        return ApplicationResult<WorkflowDefinition>.Success(existing);
    }

    /// <summary>
    /// Retrieves the immutable revision history for a workflow definition.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the ordered revisions or not-found failure.</returns>
    public async Task<ApplicationResult<IReadOnlyList<WorkflowRevision>>> GetRevisionsAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            return ApplicationResult<IReadOnlyList<WorkflowRevision>>.NotFound("Workflow was not found.");
        }

        var revisions = await repository.GetRevisionsAsync(new WorkflowId(id), cancellationToken);
        return revisions is null
            ? ApplicationResult<IReadOnlyList<WorkflowRevision>>.NotFound($"Workflow '{id}' was not found.")
            : ApplicationResult<IReadOnlyList<WorkflowRevision>>.Success(revisions);
    }

    /// <summary>
    /// Validates a candidate workflow definition without persisting any changes.
    /// </summary>
    /// <param name="command">The validation command.</param>
    /// <returns>The <see cref="WorkflowValidationResult"/> describing validity and any errors.</returns>
    public WorkflowValidationResult Validate(ValidateWorkflowCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var steps = MapSteps(command.Steps);
        return WorkflowDomainValidator.ValidateDefinition(command.Name, command.Description, steps);
    }

    /// <summary>
    /// Converts application step inputs into immutable domain <see cref="WorkflowStep"/> objects.
    /// </summary>
    /// <param name="inputs">The step inputs from a command.</param>
    /// <returns>A read-only list of domain steps.</returns>
    private static IReadOnlyList<WorkflowStep> MapSteps(IReadOnlyList<WorkflowStepInput>? inputs)
    {
        if (inputs is null)
        {
            return [];
        }

        var mapped = new List<WorkflowStep>(inputs.Count);
        foreach (var input in inputs)
        {
            if (input is null)
            {
                mapped.Add(null!);
                continue;
            }

            mapped.Add(new WorkflowStep(input.Id, input.ActivityType, input.Name, input.Parameters));
        }

        return mapped;
    }
}
