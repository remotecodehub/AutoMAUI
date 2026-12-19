using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// Exposes REST endpoints for starting, inspecting, listing, and canceling workflow executions.
/// </summary>
/// <param name="executionService">The application service orchestrating workflow executions.</param>
[ApiController]
public sealed class WorkflowExecutionsController(IWorkflowExecutionService executionService) : ControllerBase
{
    /// <summary>
    /// Starts an execution for the latest immutable revision of the specified workflow.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The persisted execution response or Problem Details on failure.</returns>
    [HttpPost("api/workflows/{id:guid}/executions")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsExecute)]
    [ProducesResponseType<WorkflowExecutionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> StartLatest(Guid id, CancellationToken cancellationToken)
    {
        var result = await executionService.StartLatestAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { executionId = response.Id }, response);
    }

    /// <summary>
    /// Starts an execution bound to a specific immutable revision of the specified workflow.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="revisionId">The immutable revision identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The persisted execution response or Problem Details on failure.</returns>
    [HttpPost("api/workflows/{id:guid}/revisions/{revisionId:guid}/executions")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsExecute)]
    [ProducesResponseType<WorkflowExecutionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> StartRevision(Guid id, Guid revisionId, CancellationToken cancellationToken)
    {
        var result = await executionService.StartRevisionAsync(id, revisionId, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { executionId = response.Id }, response);
    }

    /// <summary>
    /// Lists all executions associated with the specified workflow.
    /// </summary>
    /// <param name="id">The workflow identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The list of workflow executions or HTTP 404 Problem Details.</returns>
    [HttpGet("api/workflows/{id:guid}/executions")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<IReadOnlyList<WorkflowExecutionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListByWorkflow(Guid id, CancellationToken cancellationToken)
    {
        var result = await executionService.ListByWorkflowIdAsync(id, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = result.Value!.Select(MapResponse).ToArray();
        return Ok(response);
    }

    /// <summary>
    /// Retrieves execution details by execution identifier.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The execution response or HTTP 404 Problem Details.</returns>
    [HttpGet("api/executions/{executionId:guid}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<WorkflowExecutionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid executionId, CancellationToken cancellationToken)
    {
        var result = await executionService.GetByIdAsync(executionId, cancellationToken);
        return result.IsSuccess
            ? Ok(MapResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Requests cancellation of an execution and returns its reconciled status.
    /// </summary>
    /// <param name="executionId">The execution identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The reconciled execution response or Problem Details on error.</returns>
    [HttpPost("api/executions/{executionId:guid}/cancel")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsExecute)]
    [ProducesResponseType<WorkflowExecutionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid executionId, CancellationToken cancellationToken)
    {
        var result = await executionService.CancelAsync(executionId, cancellationToken);
        return result.IsSuccess
            ? Ok(MapResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Maps a failed <see cref="ApplicationResult{T}"/> into a consistent RFC 9457 Problem Details response.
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
                title: "Workflow execution conflict.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.RuntimeFailure => Problem(
                title: "Workflow runtime failure.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Problem(
                title: "An unexpected error occurred.",
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Builds a <see cref="ValidationProblemDetails"/> response from execution validation failures.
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
            title: "One or more workflow execution validation errors occurred.",
            detail: result.ErrorMessage,
            statusCode: StatusCodes.Status400BadRequest,
            modelStateDictionary: ModelState);
    }

    /// <summary>
    /// Maps a domain <see cref="WorkflowExecutionRecord"/> to an HTTP response DTO.
    /// </summary>
    /// <param name="record">The domain execution record.</param>
    /// <returns>The mapped <see cref="WorkflowExecutionResponse"/>.</returns>
    private static WorkflowExecutionResponse MapResponse(WorkflowExecutionRecord record)
    {
        return new WorkflowExecutionResponse(
            record.Id.Value,
            record.WorkflowId.Value,
            record.WorkflowRevisionId.Value,
            record.RevisionNumber,
            record.Status,
            record.RuntimeInstanceId,
            record.CreatedAtUtc,
            record.StartedAtUtc,
            record.CompletedAtUtc,
            record.FailureMessage,
            record.Outputs);
    }
}
