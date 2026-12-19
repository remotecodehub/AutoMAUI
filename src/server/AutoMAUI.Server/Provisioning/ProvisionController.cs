using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using Microsoft.AspNetCore.Mvc;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// Exposes versioned REST endpoints (<c>/api/v1/provision</c>) for provisioning, monitoring,
/// health-checking, refreshing, retrying, and terminating external GPU and Google Colab inference instances.
/// Never exposes provider API keys, Hugging Face tokens, Colab ADC credentials, or Cloudflare tunnel tokens.
/// </summary>
/// <param name="provisioningService">The application service orchestrating compute provisioning and health checks.</param>
[ApiController]
[Route("api/v1/provision")]
[Produces("application/json")]
public sealed class ProvisionController(IInferenceProvisioningService provisioningService) : ControllerBase
{
    /// <summary>
    /// Initiates provisioning of an inference instance on the selected compute provider.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Provision(
        [FromBody] ProvisionInferenceRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ProvisionInferenceCommand(
            request.Provider,
            request.ModelRepoId,
            request.ModelFilename,
            request.ModelRevision,
            request.GpuType,
            request.GpuCount,
            request.MinVramGb,
            request.MaxHourlyPriceUsd,
            request.ContextSize,
            request.GpuLayers,
            request.TunnelMode,
            request.DockerImage,
            request.ColabSessionName,
            request.AllowDuplicateActive);

        var result = await provisioningService.ProvisionAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapInstanceResponse(result.Value!);
        return CreatedAtAction(nameof(GetInstance), new { instanceId = response.Id }, response);
    }

    /// <summary>
    /// Lists all tracked inference instances across all compute providers.
    /// </summary>
    [HttpGet("instances")]
    [ProducesResponseType<IReadOnlyList<ProvisionedInstanceResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListInstances(CancellationToken cancellationToken)
    {
        var list = await provisioningService.ListInstancesAsync(cancellationToken);
        return Ok(list.Select(MapInstanceResponse).ToArray());
    }

    /// <summary>
    /// Lists currently active (non-failed, non-terminated) inference instances.
    /// </summary>
    [HttpGet("instances/active")]
    [ProducesResponseType<IReadOnlyList<ProvisionedInstanceResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListActiveInstances(CancellationToken cancellationToken)
    {
        var list = await provisioningService.ListActiveInstancesAsync(cancellationToken);
        return Ok(list.Select(MapInstanceResponse).ToArray());
    }

    /// <summary>
    /// Retrieves detailed state for a specific inference provisioning operation / instance.
    /// </summary>
    [HttpGet("instances/{instanceId:guid}")]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetInstance(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.GetInstanceAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Retrieves Google Colab notebook execution and session status without triggering re-provisioning.
    /// </summary>
    [HttpGet("instances/{instanceId:guid}/colab")]
    [ProducesResponseType<ColabNotebookStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetColabStatus(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.GetColabStatusAsync(instanceId, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var status = result.Value!;
        return Ok(new ColabNotebookStatusResponse(
            instanceId,
            status.IsReachable,
            status.State,
            status.InferenceEndpoint,
            status.TunnelEndpoint,
            status.NotebookExecutionStatus,
            status.SafeDiagnosticMessage));
    }

    /// <summary>
    /// Retrieves the currently active, ready inference endpoint metadata.
    /// </summary>
    [HttpGet("endpoint")]
    [ProducesResponseType<CurrentInferenceEndpointResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentEndpoint(CancellationToken cancellationToken)
    {
        var result = await provisioningService.GetCurrentReadyEndpointAsync(cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var op = result.Value!;
        return Ok(new CurrentInferenceEndpointResponse(
            op.Id,
            op.Provider,
            op.ProviderResourceId,
            op.ModelFilename,
            op.InferenceEndpoint!,
            op.TunnelMode,
            op.LastHealthCheckAtUtc));
    }

    /// <summary>
    /// Executes comprehensive, independent inference readiness checks (<c>/v1/models</c> + smoke test)
    /// across all configured and active inference instances.
    /// </summary>
    [HttpGet("health")]
    [ProducesResponseType<AggregateInferenceHealthReport>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AggregateInferenceHealthReport>> CheckHealth(CancellationToken cancellationToken)
    {
        var report = await provisioningService.CheckHealthAsync(cancellationToken);
        return Ok(report);
    }

    /// <summary>
    /// Returns the most recently cached aggregate inference health check report without triggering new HTTP probes.
    /// </summary>
    [HttpGet("health/latest")]
    [ProducesResponseType<AggregateInferenceHealthReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public IActionResult GetLatestHealth()
    {
        var latest = provisioningService.GetLatestHealthReport();
        return latest is null
            ? Problem(
                title: "No inference health check has been executed yet.",
                detail: "Call GET /api/v1/provision/health to execute an inference readiness sweep.",
                statusCode: StatusCodes.Status404NotFound)
            : Ok(latest);
    }

    /// <summary>
    /// Executes a comprehensive readiness check for a single inference instance.
    /// </summary>
    [HttpGet("instances/{instanceId:guid}/health")]
    [ProducesResponseType<InferenceInstanceHealthReport>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CheckInstanceHealth(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.CheckInstanceHealthAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToErrorResult(result);
    }

    /// <summary>
    /// Explicitly terminates an external GPU instance or Google Colab notebook session.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/terminate")]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Terminate(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.TerminateAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Safely retries a failed or unhealthy provisioning operation.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/retry")]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Retry(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.RetryAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Refreshes provider-side status and endpoint metadata for an active instance.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/refresh-endpoint")]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RefreshEndpoint(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.RefreshEndpointAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Maps a failed <see cref="ApplicationResult{T}"/> into a secret-free Problem Details response.
    /// </summary>
    private IActionResult ToErrorResult<T>(ApplicationResult<T> result)
    {
        return result.ErrorKind switch
        {
            ApplicationErrorKind.Validation => CreateValidationProblem(result),
            ApplicationErrorKind.NotFound => Problem(
                title: "Provisioned resource not found.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(
                title: "Provisioning conflict.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.RuntimeFailure => Problem(
                title: "Compute provider error.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status502BadGateway),
            _ => Problem(
                title: "An unexpected provisioning error occurred.",
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Builds a <see cref="ValidationProblemDetails"/> response from validation errors.
    /// </summary>
    private IActionResult CreateValidationProblem<T>(ApplicationResult<T> result)
    {
        var problem = new ValidationProblemDetails
        {
            Title = "One or more provisioning validation errors occurred.",
            Detail = result.ErrorMessage,
            Status = StatusCodes.Status400BadRequest,
            Instance = HttpContext.Request.Path
        };

        foreach (var group in result.ValidationErrors.GroupBy(static e => e.Field, StringComparer.Ordinal))
        {
            problem.Errors[group.Key] = group.Select(static e => $"{e.Code}: {e.Message}").ToArray();
        }

        return BadRequest(problem);
    }

    /// <summary>
    /// Maps a domain <see cref="ProvisioningOperation"/> to a secret-free HTTP response DTO.
    /// </summary>
    private static ProvisionedInstanceResponse MapInstanceResponse(ProvisioningOperation op)
    {
        return new ProvisionedInstanceResponse(
            op.Id,
            op.Provider,
            op.ProviderResourceId,
            op.RuntimeRole,
            op.ModelRepoId,
            op.ModelFilename,
            op.ModelRevision,
            op.RequestedGpuType,
            op.RequestedGpuCount,
            op.RequestedVramGb,
            op.ContextSize,
            op.GpuLayers,
            op.State,
            op.InferenceEndpoint,
            op.TunnelMode,
            op.TunnelEndpoint,
            op.NotebookSessionName,
            op.NotebookExecutionStatus,
            op.CreatedAtUtc,
            op.UpdatedAtUtc,
            op.LastHealthCheckAtUtc,
            op.LastErrorCode,
            op.LastErrorMessage,
            op.TerminatedAtUtc,
            op.IsStaleEndpoint,
            op.IsActive);
    }
}
