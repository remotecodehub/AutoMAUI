using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Workflows.Authoring;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// Exposes versioned REST endpoints (<c>/api/v1/workflows/proposals</c>) for LLM-assisted natural-language
/// workflow proposal generation, independent validation, and explicit caller approval before persistence.
/// </summary>
/// <param name="authoringService">The unified workflow authoring application service.</param>
[ApiController]
[Route("api/v1/workflows/proposals")]
[Produces("application/json")]
public sealed class WorkflowProposalsController(IWorkflowAuthoringService authoringService) : ControllerBase
{
    /// <summary>
    /// Generates a structured, server-validated workflow proposal draft from natural language.
    /// Never persists or executes the workflow.
    /// </summary>
    /// <param name="request">The natural-language workflow proposal request.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the proposal draft and validation diagnostics, or Problem Details on failure.</returns>
    [HttpPost("generate")]
    [Authorize(Policy = AutoMauiPermissions.InferenceChat)]
    [ProducesResponseType<WorkflowProposalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status504GatewayTimeout)]
    public async Task<IActionResult> Generate(
        [FromBody] GenerateWorkflowProposalRequest request,
        CancellationToken cancellationToken)
    {
        var outcome = await authoringService.GenerateProposalAsync(
            new GenerateWorkflowProposalCommand(request.Prompt, request.PreferredWorkflowName, request.MaxSteps),
            cancellationToken);

        if (!outcome.IsGenerated || outcome.Proposal is null)
        {
            return ToProposalFailureResult(outcome);
        }

        var draft = outcome.Proposal;
        var steps = draft.Steps
            .Select(static step => new WorkflowStepDto
            {
                Id = step.Id,
                ActivityType = step.ActivityType,
                Name = step.Name,
                Parameters = step.Parameters is null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : new Dictionary<string, string>(step.Parameters, StringComparer.Ordinal)
            })
            .ToArray();

        var manifests = draft.ReferencedManifests
            .Select(static m => new WorkflowProposalManifestReferenceResponse(m.ManifestId, m.Version))
            .ToArray();

        var errors = draft.Validation.Errors
            .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
            .ToArray();

        return Ok(new WorkflowProposalResponse(
            draft.ProposalId,
            draft.GeneratedAtUtc,
            draft.ModelId,
            draft.Name,
            draft.Description,
            draft.Rationale,
            steps,
            manifests,
            draft.Validation.IsValid,
            errors,
            draft.RequiresExplicitApproval,
            draft.IsPersisted,
            draft.IsExecuted));
    }

    /// <summary>
    /// Re-validates a draft workflow proposal against the current activity catalog and custom manifest registry without persisting it.
    /// </summary>
    /// <param name="request">The candidate proposal definition.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with structured validation diagnostics.</returns>
    [HttpPost("validate")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ValidateWorkflowResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ValidateWorkflowResponse>> Validate(
        [FromBody] ValidateWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await authoringService.ValidateDefinitionAsync(
            new ValidateWorkflowCommand(request.Name, request.Description, WorkflowAuthoringController.MapStepInputs(request.Steps)),
            cancellationToken);

        return Ok(new ValidateWorkflowResponse(
            validation.IsValid,
            validation.Errors
                .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
                .ToArray()));
    }

    /// <summary>
    /// Explicitly approves a workflow proposal, re-validates it against current server contracts and manifests,
    /// and persists it as a new workflow or new immutable revision. Never executes the workflow automatically.
    /// </summary>
    /// <param name="request">The explicit approval request.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 201 Created (new workflow) or HTTP 200 OK (updated revision), or Problem Details on rejection.</returns>
    [HttpPost("approve")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsApprove)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<WorkflowDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Approve(
        [FromBody] ApproveWorkflowProposalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authoringService.ApproveProposalAsync(
            new ApproveWorkflowProposalCommand(
                request.Approved,
                request.Name,
                request.Description,
                WorkflowAuthoringController.MapStepInputs(request.Steps),
                request.TargetWorkflowId,
                request.ExpectedRevisionNumber,
                request.TargetStatus),
            cancellationToken);

        if (!result.IsSuccess)
        {
            return ToApprovalErrorResult(result);
        }

        var response = WorkflowAuthoringController.MapDetailResponse(result.Value!);
        return request.TargetWorkflowId.HasValue
            ? Ok(response)
            : Created($"/api/workflows/{response.Id}", response);
    }

    /// <summary>
    /// Maps an inference or request failure during proposal generation to a safe Problem Details response.
    /// </summary>
    private IActionResult ToProposalFailureResult(GenerateWorkflowProposalOutcome outcome)
    {
        if (outcome.InferenceErrorKind == InferenceErrorKind.Validation)
        {
            var problem = new ValidationProblemDetails
            {
                Title = "Workflow proposal request is invalid.",
                Detail = outcome.ErrorMessage,
                Status = StatusCodes.Status400BadRequest,
                Instance = HttpContext.Request.Path
            };

            foreach (var group in outcome.ValidationErrors.GroupBy(static e => e.Field, StringComparer.Ordinal))
            {
                problem.Errors[group.Key] = group.Select(static e => $"{e.Code}: {e.Message}").ToArray();
            }

            problem.Extensions["validationErrors"] = outcome.ValidationErrors
                .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
                .ToArray();

            return BadRequest(problem);
        }

        var (statusCode, title) = outcome.InferenceErrorKind switch
        {
            InferenceErrorKind.Unavailable => (StatusCodes.Status503ServiceUnavailable, "Inference provider is unavailable."),
            InferenceErrorKind.Timeout => (StatusCodes.Status504GatewayTimeout, "Inference proposal generation timed out."),
            InferenceErrorKind.Canceled => (StatusCodes.Status499ClientClosedRequest, "Inference proposal generation was canceled."),
            InferenceErrorKind.InvalidResponse or InferenceErrorKind.ResponseTooLarge =>
                (StatusCodes.Status502BadGateway, "Inference provider returned an invalid or oversized workflow proposal."),
            _ => (StatusCodes.Status502BadGateway, "Inference provider failed while generating workflow proposal.")
        };

        var details = new ProblemDetails
        {
            Title = title,
            Detail = outcome.ErrorMessage,
            Status = statusCode,
            Instance = HttpContext.Request.Path
        };
        details.Extensions["errorKind"] = outcome.InferenceErrorKind?.ToString() ?? "Unknown";
        if (outcome.ValidationErrors.Count > 0)
        {
            details.Extensions["validationErrors"] = outcome.ValidationErrors
                .Select(static e => new WorkflowValidationErrorResponse(e.Code, e.Field, e.Message))
                .ToArray();
        }

        return StatusCode(statusCode, details);
    }

    /// <summary>
    /// Maps a failed approval <see cref="ApplicationResult{T}"/> into a consistent Problem Details response.
    /// </summary>
    private IActionResult ToApprovalErrorResult<T>(ApplicationResult<T> result)
    {
        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => CreateValidationProblem(result),
            ApplicationErrorKind.NotFound => Problem(
                title: "Target workflow was not found.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(
                title: "Workflow approval conflict.",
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
    private IActionResult CreateValidationProblem<T>(ApplicationResult<T> result)
    {
        var problem = new ValidationProblemDetails
        {
            Title = "Workflow proposal approval validation failed.",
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
}
