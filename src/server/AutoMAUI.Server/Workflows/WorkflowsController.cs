using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// Exposes REST endpoints for managing workflow definitions, immutable revisions, and validation.
/// </summary>
/// <param name="workflowService">The application service handling workflow use cases.</param>
[ApiController]
[Route("api/workflows")]
public sealed class WorkflowsController(IWorkflowService workflowService) : ControllerBase
{
    /// <summary>
    /// Creates a new workflow definition with revision 1.
    /// </summary>
    /// <param name="request">The workflow creation payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The created workflow detail response or Problem Details on error.</returns>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsCreate)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateWorkflowCommand(
            request.Name,
            request.Description,
            MapStepInputs(request.Steps));

        var result = await workflowService.CreateAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapDetailResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    /// <summary>
    /// Lists all persisted workflow definitions.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The list of workflow summaries.</returns>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<IReadOnlyList<WorkflowSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<WorkflowSummaryResponse>>> List(CancellationToken cancellationToken)
    {
        var workflows = await workflowService.ListAsync(cancellationToken);
        var response = workflows.Select(MapSummaryResponse).ToArray();
        return Ok(response);
    }

    /// <summary>
    /// Retrieves a single workflow definition and its latest revision by identifier.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The workflow detail response or HTTP 404 Problem Details.</returns>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await workflowService.GetByIdAsync(id, cancellationToken);
        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Updates a workflow definition by creating and persisting a new immutable revision.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="request">The workflow update payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The updated workflow detail response or Problem Details on error.</returns>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsUpdate)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateWorkflowCommand(
            id,
            request.Name,
            request.Description,
            request.Status,
            MapStepInputs(request.Steps),
            request.ExpectedRevisionNumber);

        var result = await workflowService.UpdateAsync(command, cancellationToken);
        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Retrieves the immutable revision history for a workflow definition.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The ordered list of revisions or HTTP 404 Problem Details.</returns>
    [HttpGet("{id:guid}/revisions")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<IReadOnlyList<WorkflowRevisionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRevisions(Guid id, CancellationToken cancellationToken)
    {
        var result = await workflowService.GetRevisionsAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = result.Value!.Select(MapRevisionResponse).ToArray();
        return Ok(response);
    }

    /// <summary>
    /// Validates a candidate workflow definition without persisting it.
    /// </summary>
    /// <param name="request">The candidate workflow definition payload.</param>
    /// <returns>The validation outcome and any structured errors.</returns>
    [HttpPost("validate")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ValidateWorkflowResponse>(StatusCodes.Status200OK)]
    public ActionResult<ValidateWorkflowResponse> Validate([FromBody] ValidateWorkflowRequest request)
    {
        var command = new ValidateWorkflowCommand(
            request.Name,
            request.Description,
            MapStepInputs(request.Steps));

        var validation = workflowService.Validate(command);

        var response = new ValidateWorkflowResponse(
            validation.IsValid,
            validation.Errors
                .Select(static error => new WorkflowValidationErrorResponse(error.Code, error.Field, error.Message))
                .ToArray());

        return Ok(response);
    }

    /// <summary>
    /// Converts a failed <see cref="ApplicationResult{T}"/> into a consistent Problem Details response.
    /// </summary>
    /// <typeparam name="T">The result payload type.</typeparam>
    /// <param name="result">The failed application result.</param>
    /// <returns>An <see cref="IActionResult"/> producing Problem Details.</returns>
    private IActionResult ToErrorResult<T>(ApplicationResult<T> result)
    {
        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => CreateValidationProblemResult(result),
            ApplicationErrorKind.NotFound => Problem(
                title: "Resource not found.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(
                title: "Workflow conflict.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),
            _ => Problem(
                title: "An unexpected error occurred.",
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Builds a <see cref="ValidationProblemDetails"/> response from application validation errors.
    /// </summary>
    /// <typeparam name="T">The result payload type.</typeparam>
    /// <param name="result">The failed validation result.</param>
    /// <returns>A 400 Bad Request validation problem result.</returns>
    private IActionResult CreateValidationProblemResult<T>(ApplicationResult<T> result)
    {
        foreach (var error in result.ValidationErrors)
        {
            ModelState.AddModelError(error.Field, error.Message);
        }

        return ValidationProblem(
            title: "One or more workflow validation errors occurred.",
            detail: result.ErrorMessage,
            statusCode: StatusCodes.Status400BadRequest,
            modelStateDictionary: ModelState);
    }

    /// <summary>
    /// Maps HTTP step DTOs to application step input records.
    /// </summary>
    /// <param name="steps">The HTTP step DTOs.</param>
    /// <returns>A read-only list of application step inputs.</returns>
    private static IReadOnlyList<WorkflowStepInput> MapStepInputs(IReadOnlyList<WorkflowStepDto>? steps)
    {
        if (steps is null)
        {
            return [];
        }

        return steps
            .Select(static step => step is null
                ? null!
                : new WorkflowStepInput(step.Id, step.ActivityType, step.Name, step.Parameters))
            .ToArray();
    }

    /// <summary>
    /// Maps a domain <see cref="WorkflowDefinition"/> to a summary HTTP response.
    /// </summary>
    /// <param name="workflow">The domain workflow definition.</param>
    /// <returns>The summary response DTO.</returns>
    private static WorkflowSummaryResponse MapSummaryResponse(WorkflowDefinition workflow)
    {
        return new WorkflowSummaryResponse(
            workflow.Id.Value,
            workflow.Name,
            workflow.Description,
            workflow.Status,
            workflow.CurrentRevisionNumber,
            workflow.CreatedAtUtc,
            workflow.UpdatedAtUtc);
    }

    /// <summary>
    /// Maps a domain <see cref="WorkflowDefinition"/> to a detailed HTTP response.
    /// </summary>
    /// <param name="workflow">The domain workflow definition.</param>
    /// <returns>The detail response DTO.</returns>
    private static WorkflowDetailResponse MapDetailResponse(WorkflowDefinition workflow)
    {
        return new WorkflowDetailResponse(
            workflow.Id.Value,
            workflow.Name,
            workflow.Description,
            workflow.Status,
            workflow.CurrentRevisionNumber,
            workflow.CreatedAtUtc,
            workflow.UpdatedAtUtc,
            MapRevisionResponse(workflow.LatestRevision));
    }

    /// <summary>
    /// Maps a domain <see cref="WorkflowRevision"/> to an HTTP revision response.
    /// </summary>
    /// <param name="revision">The domain workflow revision.</param>
    /// <returns>The revision response DTO.</returns>
    private static WorkflowRevisionResponse MapRevisionResponse(WorkflowRevision revision)
    {
        var steps = revision.Steps
            .Select(static step => new WorkflowStepDto
            {
                Id = step.Id,
                ActivityType = step.ActivityType,
                Name = step.Name,
                Parameters = new Dictionary<string, string>(step.Parameters, StringComparer.Ordinal)
            })
            .ToArray();

        return new WorkflowRevisionResponse(
            revision.Id.Value,
            revision.WorkflowId.Value,
            revision.RevisionNumber,
            revision.Name,
            revision.Description,
            steps,
            revision.CreatedAtUtc);
    }
}
