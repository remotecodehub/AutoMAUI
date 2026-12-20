using System.Net;
using System.Security.Cryptography;
using System.Text;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Contracts;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Provisioning;

/// <summary>
/// Exposes versioned REST endpoints (<c>/api/v1/provision</c>) for provisioning, monitoring,
/// health-checking, refreshing, retrying, and terminating external GPU and Google Colab inference instances.
/// Never exposes provider API keys, Hugging Face tokens, Colab ADC credentials, or Cloudflare tunnel tokens.
/// </summary>
/// <param name="provisioningService">The application service orchestrating compute provisioning and health checks.</param>
/// <param name="provisioningOptions">The live provisioning configuration options.</param>
/// <param name="hostEnvironment">The current ASP.NET Core hosting environment.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
[ApiController]
[Route("api/v1/provision")]
[Produces("application/json")]
public sealed class ProvisionController(
    IInferenceProvisioningService provisioningService,
    IOptions<ProvisioningOptions> provisioningOptions,
    IHostEnvironment hostEnvironment,
    TimeProvider timeProvider) : ControllerBase
{
    /// <summary>HTTP header carrying the bootstrap administrative key for opt-in development secret configuration.</summary>
    private const string AdminKeyHeaderName = "X-AutoMAUI-Admin-Key";

    /// <summary>Synchronization lock protecting in-memory administrative configuration updates.</summary>
    private static readonly Lock AdminConfigLock = new();

    /// <summary>UTC timestamp of the last in-memory administrative configuration update.</summary>
    private static DateTimeOffset? _lastAdminConfigUpdateUtc;
    /// <summary>
    /// Initiates provisioning of an inference instance on the selected compute provider.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesCreate)]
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
            request.AllowDuplicateActive,
            request.KaggleExecutionMode,
            request.KaggleKernelSlug,
            request.ProviderProfileId);

        var result = await provisioningService.ProvisionAsync(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapInstanceResponse(result.Value!);
        return CreatedAtAction(nameof(GetInstance), new { instanceId = response.Id }, response);
    }

    /// <summary>
    /// Lists all registered compute providers along with their billing tier, execution model, and operational limitations.
    /// </summary>
    [HttpGet("providers")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
    [ProducesResponseType<IReadOnlyList<ComputeProviderCapabilityMetadata>>(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<ComputeProviderCapabilityMetadata>> ListProviders()
    {
        return Ok(provisioningService.GetProviderCapabilities());
    }

    /// <summary>
    /// Lists tracked inference instances across all compute providers (excluding archived local records by default).
    /// </summary>
    [HttpGet("instances")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
    [ProducesResponseType<IReadOnlyList<ProvisionedInstanceResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProvisionedInstanceResponse>>> ListInstances(
        [FromQuery] bool includeArchived = false,
        CancellationToken cancellationToken = default)
    {
        var list = await provisioningService.ListInstancesAsync(includeArchived, cancellationToken);
        return Ok(list.Select(MapInstanceResponse).ToArray());
    }

    /// <summary>
    /// Lists currently active (non-failed, non-terminated) inference instances.
    /// </summary>
    [HttpGet("instances/active")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRead)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesTerminate)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesCreate)]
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
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRefresh)]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RefreshEndpoint(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.RefreshEndpointAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Connects the AutoMAUI inference router to an active, ready instance and sets it as the single primary endpoint.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/connect")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRefresh)]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Connect(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.ConnectAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Locally disconnects an active instance without terminating the remote cloud host or destroying its configuration.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/disconnect")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRefresh)]
    [ProducesResponseType<ProvisionedInstanceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Disconnect(Guid instanceId, CancellationToken cancellationToken)
    {
        var result = await provisioningService.DisconnectAsync(instanceId, cancellationToken);
        return result.IsSuccess ? Ok(MapInstanceResponse(result.Value!)) : ToErrorResult(result);
    }

    /// <summary>
    /// Safely archives/removes a local historical instance record after verifying remote cleanup status.
    /// </summary>
    [HttpPost("instances/{instanceId:guid}/archive")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesTerminate)]
    [ProducesResponseType<ArchiveInstanceResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Archive(
        Guid instanceId,
        [FromQuery] bool forceLocalRemoval = false,
        CancellationToken cancellationToken = default)
    {
        var result = await provisioningService.ArchiveAsync(instanceId, forceLocalRemoval, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : ToErrorResult(result);
    }

    /// <summary>
    /// Reconciles stale, orphaned, or failed instance records against provider state.
    /// </summary>
    [HttpPost("reconcile")]
    [Authorize(Policy = AutoMauiPermissions.ProvisioningInstancesRefresh)]
    [ProducesResponseType<ReconcileInstancesReport>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReconcileInstancesReport>> Reconcile(CancellationToken cancellationToken)
    {
        var report = await provisioningService.ReconcileAsync(cancellationToken);
        return Ok(report);
    }

    /// <summary>
    /// Returns secret-free metadata indicating which provider and runtime secrets are configured.
    /// Requires opt-in <c>Provisioning:AdminConfiguration:Enabled</c>, HTTPS (or loopback/opted-in Development),
    /// and a valid <c>X-AutoMAUI-Admin-Key</c> header. Never returns secret values.
    /// </summary>
    [HttpGet("admin/config")]
    [ProducesResponseType<AdminConfigurationStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public IActionResult GetAdminConfigurationStatus()
    {
        var authFailure = ValidateAdminConfigurationAccess();
        if (authFailure is not null)
        {
            return authFailure;
        }

        return Ok(BuildAdminConfigurationStatus());
    }

    /// <summary>
    /// Updates in-memory provider credentials and non-secret runtime defaults for opt-in desktop setup testing.
    /// Secrets are never persisted to SQLite, never logged, and never returned in responses.
    /// </summary>
    [HttpPut("admin/config")]
    [ProducesResponseType<AdminConfigurationStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public IActionResult UpdateAdminConfiguration([FromBody] UpdateAdminConfigurationRequest request)
    {
        var authFailure = ValidateAdminConfigurationAccess();
        if (authFailure is not null)
        {
            return authFailure;
        }

        if (request is null)
        {
            return Problem(
                title: "Invalid administrative configuration request.",
                detail: "A JSON request body is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var options = provisioningOptions.Value;
        lock (AdminConfigLock)
        {
            if (request.RunPodApiKey is not null)
            {
                options.RunPod.ApiKey = NormalizeOptionalValue(request.RunPodApiKey);
            }

            if (request.VastAiApiKey is not null)
            {
                options.VastAi.ApiKey = NormalizeOptionalValue(request.VastAiApiKey);
            }

            if (request.LambdaCloudApiKey is not null)
            {
                options.LambdaCloud.ApiKey = NormalizeOptionalValue(request.LambdaCloudApiKey);
            }

            if (request.HuggingFaceToken is not null)
            {
                options.HuggingFaceToken = NormalizeOptionalValue(request.HuggingFaceToken);
            }

            if (request.InferenceApiKey is not null)
            {
                options.InferenceApiKey = NormalizeOptionalValue(request.InferenceApiKey);
            }

            if (request.CloudflareTunnelToken is not null)
            {
                options.Cloudflare.TunnelToken = NormalizeOptionalValue(request.CloudflareTunnelToken);
            }

            if (request.CloudflareTunnelHostname is not null)
            {
                options.Cloudflare.TunnelHostname = NormalizeOptionalValue(request.CloudflareTunnelHostname);
            }

            if (!string.IsNullOrWhiteSpace(request.DefaultDockerImage))
            {
                options.DefaultDockerImage = request.DefaultDockerImage.Trim();
            }

            _lastAdminConfigUpdateUtc = timeProvider.GetUtcNow();
        }

        return Ok(BuildAdminConfigurationStatus());
    }

    /// <summary>
    /// Validates fail-closed opt-in settings, transport security, and constant-time administrative key equality.
    /// </summary>
    private IActionResult? ValidateAdminConfigurationAccess()
    {
        var admin = provisioningOptions.Value.AdminConfiguration;
        if (!admin.Enabled || string.IsNullOrWhiteSpace(admin.BootstrapAdminKey))
        {
            return Problem(
                title: "Administrative configuration is disabled.",
                detail: "Enable Provisioning:AdminConfiguration:Enabled and configure BootstrapAdminKey on the Server to use this endpoint.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (!HttpContext.Request.IsHttps)
        {
            var isLoopback = HttpContext.Connection.RemoteIpAddress is null ||
                             IPAddress.IsLoopback(HttpContext.Connection.RemoteIpAddress);
            var allowDevHttp = hostEnvironment.IsDevelopment() && (isLoopback || admin.AllowHttpInDevelopment);
            if (!allowDevHttp)
            {
                return Problem(
                    title: "HTTPS is required for administrative secret configuration.",
                    detail: "Transmit administrative secrets over HTTPS (or loopback/opted-in Development only).",
                    statusCode: StatusCodes.Status403Forbidden);
            }
        }

        if (!HttpContext.Request.Headers.TryGetValue(AdminKeyHeaderName, out var providedValues) ||
            string.IsNullOrWhiteSpace(providedValues.ToString()))
        {
            return Problem(
                title: "Administrative authorization required.",
                detail: $"Provide a valid {AdminKeyHeaderName} header.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var expectedBytes = Encoding.UTF8.GetBytes(admin.BootstrapAdminKey.Trim());
        var providedBytes = Encoding.UTF8.GetBytes(providedValues.ToString().Trim());
        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            return Problem(
                title: "Invalid administrative key.",
                detail: "The supplied administrative key was rejected.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        return null;
    }

    /// <summary>Builds a secret-free status snapshot from current <see cref="ProvisioningOptions"/>.</summary>
    private AdminConfigurationStatusResponse BuildAdminConfigurationStatus()
    {
        var options = provisioningOptions.Value;
        lock (AdminConfigLock)
        {
            return new AdminConfigurationStatusResponse(
                AdminConfigurationEnabled: options.AdminConfiguration.Enabled,
                RunPodApiKeyConfigured: !string.IsNullOrWhiteSpace(options.RunPod.ApiKey),
                VastAiApiKeyConfigured: !string.IsNullOrWhiteSpace(options.VastAi.ApiKey),
                LambdaCloudApiKeyConfigured: !string.IsNullOrWhiteSpace(options.LambdaCloud.ApiKey),
                HuggingFaceTokenConfigured: !string.IsNullOrWhiteSpace(options.HuggingFaceToken),
                InferenceApiKeyConfigured: !string.IsNullOrWhiteSpace(options.InferenceApiKey),
                CloudflareTunnelTokenConfigured: !string.IsNullOrWhiteSpace(options.Cloudflare.TunnelToken),
                CloudflareTunnelHostname: options.Cloudflare.TunnelHostname,
                DefaultDockerImage: options.DefaultDockerImage,
                UpdatedAtUtc: _lastAdminConfigUpdateUtc);
        }
    }

    /// <summary>Trims an optional string value, converting whitespace-only input to <see langword="null"/>.</summary>
    private static string? NormalizeOptionalValue(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
            op.IsActive,
            op.SupportsLiveInferenceEndpoint,
            op.NotebookUrl,
            op.ExecutionMode,
            op.DetectedAccelerator,
            op.OutputArtifactsSummary,
            op.CompletedAtUtc,
            op.ProviderProfileId,
            op.IsConnected,
            op.IsArchived,
            op.ArchivedAtUtc);
    }
}
