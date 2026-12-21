using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Authoring;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// Exposes versioned REST endpoints (<c>/api/v1/workflows/authoring</c>) for manual workflow authoring
/// and dynamic authoring catalog discovery, converging on the canonical workflow contract and validation pipeline.
/// </summary>
/// <param name="authoringService">The unified workflow authoring application service.</param>
[ApiController]
[Route("api/v1/workflows/authoring")]
[Produces("application/json")]
public sealed class WorkflowAuthoringController(IWorkflowAuthoringService authoringService) : ControllerBase
{
    /// <summary>
    /// Retrieves the live authoring catalog composed of executable built-in Elsa activities
    /// and registered, active, non-deprecated custom action manifests.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The live authoring catalog snapshot.</returns>
    [HttpGet("catalog")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<WorkflowAuthoringCatalogResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WorkflowAuthoringCatalogResponse>> GetCatalog(CancellationToken cancellationToken)
    {
        var catalog = await authoringService.GetAuthoringCatalogAsync(cancellationToken);
        return Ok(new WorkflowAuthoringCatalogResponse(
            catalog.GeneratedAtUtc,
            catalog.OwnerScope,
            catalog.BuiltInActivities,
            catalog.CustomActions,
            typeof(WorkflowAuthoringController).Assembly.GetName().Version?.ToString(3) ?? "unknown"));
    }

    /// <summary>
    /// Validates a manually authored workflow definition against domain invariants, built-in Elsa activity contracts,
    /// and registered custom action manifests without persisting it.
    /// </summary>
    /// <param name="request">The candidate workflow definition.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>Structured validation outcome and diagnostics.</returns>
    [HttpPost("validate")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ValidateWorkflowResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ValidateWorkflowResponse>> Validate(
        [FromBody] ValidateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authoringService.ValidateDefinitionAsync(
            new ValidateWorkflowCommand(request.Name, request.Description, MapStepInputs(request.Steps)),
            cancellationToken);

        return Ok(new ValidateWorkflowResponse(
            result.IsValid,
            result.Errors
                .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
                .ToArray()));
    }

    /// <summary>
    /// Validates and persists a manually authored workflow definition as revision 1.
    /// Operates independently of inference provider availability.
    /// </summary>
    /// <param name="request">The workflow creation payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 201 Created with workflow details, or Problem Details on validation/conflict failure.</returns>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsCreate)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authoringService.CreateManualAsync(
            new CreateWorkflowCommand(request.Name, request.Description, MapStepInputs(request.Steps)),
            cancellationToken);

        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapDetailResponse(result.Value!);
        return Created($"/api/workflows/{response.Id}", response);
    }

    /// <summary>
    /// Validates and updates an existing workflow definition by appending a new immutable revision.
    /// Operates independently of inference provider availability.
    /// </summary>
    /// <param name="workflowId">The target workflow identifier.</param>
    /// <param name="request">The workflow update payload.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with updated workflow details, or Problem Details on error.</returns>
    [HttpPut("{workflowId:guid}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsUpdate)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid workflowId,
        [FromBody] UpdateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authoringService.UpdateManualAsync(
            new UpdateWorkflowCommand(
                workflowId,
                request.Name,
                request.Description,
                request.Status,
                MapStepInputs(request.Steps),
                request.ExpectedRevisionNumber),
            cancellationToken);

        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Maps a failed <see cref="ApplicationResult{T}"/> into a consistent Problem Details response.
    /// </summary>
    private IActionResult ToErrorResult<T>(ApplicationResult<T> result)
    {
        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => CreateValidationProblemResult(result),
            ApplicationErrorKind.NotFound => Problem(
                title: "Workflow resource not found.",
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
    /// Builds a <see cref="ValidationProblemDetails"/> response preserving structured validation error codes.
    /// </summary>
    private IActionResult CreateValidationProblemResult<T>(ApplicationResult<T> result)
    {
        var problem = new ValidationProblemDetails
        {
            Title = "One or more workflow authoring validation errors occurred.",
            Detail = result.ErrorMessage,
            Status = StatusCodes.Status400BadRequest,
            Instance = HttpContext.Request.Path
        };

        foreach (var group in result.ValidationErrors.GroupBy(static e => e.Field, StringComparer.Ordinal))
        {
            problem.Errors[group.Key] = group.Select(static e => $"{e.Code}: {e.Message}").ToArray();
        }

        problem.Extensions["validationErrors"] = result.ValidationErrors
            .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
            .ToArray();

        return BadRequest(problem);
    }

    /// <summary>
    /// Maps HTTP step DTOs to application step input records.
    /// </summary>
    internal static IReadOnlyList<WorkflowStepInput> MapStepInputs(IReadOnlyList<WorkflowStepDto>? steps)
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
    /// Maps a domain <see cref="WorkflowDefinition"/> to a detailed HTTP response.
    /// </summary>
    internal static WorkflowDetailResponse MapDetailResponse(WorkflowDefinition workflow)
    {
        var revision = workflow.LatestRevision;
        var steps = revision.Steps
            .Select(static step => new WorkflowStepDto
            {
                Id = step.Id,
                ActivityType = step.ActivityType,
                Name = step.Name,
                Parameters = new Dictionary<string, string>(step.Parameters, StringComparer.Ordinal)
            })
            .ToArray();

        return new WorkflowDetailResponse(
            workflow.Id.Value,
            workflow.Name,
            workflow.Description,
            workflow.Status,
            workflow.CurrentRevisionNumber,
            workflow.CreatedAtUtc,
            workflow.UpdatedAtUtc,
            new WorkflowRevisionResponse(
                revision.Id.Value,
                revision.WorkflowId.Value,
                revision.RevisionNumber,
                revision.Name,
                revision.Description,
                steps,
                revision.CreatedAtUtc));
    }
}
