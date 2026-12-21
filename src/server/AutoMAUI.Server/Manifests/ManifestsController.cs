using System.Text;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Manifests;

/// <summary>
/// Exposes versioned REST endpoints (<c>/api/v1/manifests</c>) for validating, registering, updating,
/// querying, deactivating, and removing declarative custom action manifests.
/// </summary>
/// <param name="registryService">The application service handling manifest registry use cases.</param>
/// <param name="options">Configured manifest registry options including payload limits.</param>
[ApiController]
[Route("api/v1/manifests")]
[Produces("application/json")]
public sealed class ManifestsController(
    IManifestRegistryService registryService,
    IOptions<ManifestRegistryOptions> options) : ControllerBase
{
    /// <summary>
    /// Validates a candidate custom action manifest JSON payload without persisting it.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The structured validation diagnostics and schema provenance.</returns>
    [HttpPost("validate")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [Consumes("application/json")]
    [ProducesResponseType<ValidateManifestResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ValidateManifestResponse>> Validate(CancellationToken cancellationToken)
    {
        var (rawJson, exceeded) = await ReadBoundedBodyAsync(cancellationToken);
        if (exceeded)
        {
            var limit = options.Value.MaxSubmittedManifestBytes;
            return Ok(new ValidateManifestResponse(
                IsValid: false,
                SchemaVersionUsed: null,
                RootManifestVersionUsed: null,
                SchemaSource: "PreParseLimit",
                Errors:
                [
                    new ManifestValidationErrorResponse(
                        "MANIFEST_PAYLOAD_TOO_LARGE",
                        "$",
                        $"Submitted manifest payload exceeds maximum allowed size of {limit} bytes.")
                ]));
        }

        var result = await registryService.ValidateAsync(new ValidateManifestCommand(rawJson), cancellationToken);
        var response = new ValidateManifestResponse(
            result.Validation.IsValid,
            result.Validation.SchemaVersionUsed,
            result.Validation.RootManifestVersionUsed,
            result.SchemaSource,
            result.Validation.Errors
                .Select(static e => new ManifestValidationErrorResponse(e.Code, e.Field, e.Message))
                .ToArray());

        return Ok(response);
    }

    /// <summary>
    /// Validates and registers a new custom action manifest with its initial immutable version.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 201 Created with the manifest details, or Problem Details on error.</returns>
    [HttpPost]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsCreate)]
    [Consumes("application/json")]
    [ProducesResponseType<ManifestDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Register(CancellationToken cancellationToken)
    {
        var (rawJson, exceeded) = await ReadBoundedBodyAsync(cancellationToken);
        if (exceeded)
        {
            return CreatePayloadTooLargeProblem();
        }

        var result = await registryService.RegisterAsync(new RegisterManifestCommand(rawJson), cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = MapDetailResponse(result.Value!);
        return CreatedAtAction(nameof(GetById), new { manifestId = response.ManifestId }, response);
    }

    /// <summary>
    /// Lists registered custom action manifests with pagination and optional filters.
    /// </summary>
    /// <param name="page">1-based page number (default 1).</param>
    /// <param name="pageSize">Maximum items per page (1-100, default 20).</param>
    /// <param name="status">Optional lifecycle status filter.</param>
    /// <param name="integrationFamily">Optional integration family filter.</param>
    /// <param name="distributionType">Optional package distribution type filter.</param>
    /// <param name="search">Optional case-insensitive substring search.</param>
    /// <param name="includeRemoved">Whether removed manifests should be included (default false).</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>A paginated list of manifest summaries.</returns>
    [HttpGet]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<PagedManifestListResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedManifestListResponse>> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] ManifestLifecycleStatus? status = null,
        [FromQuery] string? integrationFamily = null,
        [FromQuery] string? distributionType = null,
        [FromQuery] string? search = null,
        [FromQuery] bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var query = new ListManifestsQuery(page, pageSize, status, integrationFamily, distributionType, search, includeRemoved);
        var paged = await registryService.ListAsync(query, cancellationToken);

        var response = new PagedManifestListResponse(
            paged.Items.Select(MapSummaryResponse).ToArray(),
            paged.TotalCount,
            paged.Page,
            paged.PageSize);

        return Ok(response);
    }

    /// <summary>
    /// Retrieves a registered custom action manifest by its stable identifier.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The manifest detail response or HTTP 404 Problem Details.</returns>
    [HttpGet("{manifestId}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ManifestDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        string manifestId,
        [FromQuery] bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.GetByIdAsync(manifestId, includeRemoved, cancellationToken);
        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Retrieves the immutable version history for a registered custom action manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether versions of a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The ordered version summaries or HTTP 404 Problem Details.</returns>
    [HttpGet("{manifestId}/versions")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<IReadOnlyList<ManifestVersionSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVersions(
        string manifestId,
        [FromQuery] bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.GetVersionsAsync(manifestId, includeRemoved, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var response = result.Value!.Select(MapVersionSummaryResponse).ToArray();
        return Ok(response);
    }

    /// <summary>
    /// Retrieves a specific immutable version of a registered custom action manifest, including its original validated JSON.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="version">The exact SemVer 2.0.0 version string.</param>
    /// <param name="includeRemoved">Whether versions of a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The version detail response or HTTP 404 Problem Details.</returns>
    [HttpGet("{manifestId}/versions/{version}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ManifestVersionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVersion(
        string manifestId,
        string version,
        [FromQuery] bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.GetVersionAsync(manifestId, version, includeRemoved, cancellationToken);
        return result.IsSuccess
            ? Ok(MapVersionDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Retrieves registration status and package/execution availability metadata for a manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The package availability response or HTTP 404 Problem Details.</returns>
    [HttpGet("{manifestId}/availability")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsRead)]
    [ProducesResponseType<ManifestPackageAvailabilityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAvailability(
        string manifestId,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.GetAvailabilityAsync(manifestId, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToErrorResult(result);
        }

        var a = result.Value!;
        return Ok(new ManifestPackageAvailabilityResponse(
            a.ManifestId,
            a.Version,
            a.LifecycleStatus,
            a.PackageId,
            a.PackageVersion,
            a.DistributionType,
            a.ExecutionTarget,
            a.IsManifestRegistered,
            a.IsManifestActive,
            a.IsPackageInstalledOnHost,
            a.IsExecutionAdapterAvailable,
            a.IsAuthorizedForExecution,
            a.AvailabilityNote));
    }

    /// <summary>
    /// Registers a new strictly higher immutable version under an existing manifest identity.
    /// </summary>
    /// <param name="manifestId">The target manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency version token.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the updated manifest details, or Problem Details on error.</returns>
    [HttpPut("{manifestId}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsCreate)]
    [Consumes("application/json")]
    [ProducesResponseType<ManifestDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Update(
        string manifestId,
        [FromQuery] int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default)
    {
        var (rawJson, exceeded) = await ReadBoundedBodyAsync(cancellationToken);
        if (exceeded)
        {
            return CreatePayloadTooLargeProblem();
        }

        var result = await registryService.UpdateAsync(
            new UpdateManifestCommand(manifestId, rawJson, expectedConcurrencyVersion),
            cancellationToken);

        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Deactivates an active manifest registration while preserving all immutable versions and audit history.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency version token.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the deactivated manifest details, or Problem Details on error.</returns>
    [HttpPost("{manifestId}/deactivate")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsUpdate)]
    [ProducesResponseType<ManifestDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(
        string manifestId,
        [FromQuery] int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.DeactivateAsync(manifestId, expectedConcurrencyVersion, cancellationToken);
        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Removes a manifest from active registry visibility while retaining historical versions and audit records.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency version token.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>HTTP 200 OK with the removed manifest details, or Problem Details on error.</returns>
    [HttpDelete("{manifestId}")]
    [Authorize(Policy = AutoMauiPermissions.WorkflowsUpdate)]
    [ProducesResponseType<ManifestDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove(
        string manifestId,
        [FromQuery] int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default)
    {
        var result = await registryService.RemoveAsync(manifestId, expectedConcurrencyVersion, cancellationToken);
        return result.IsSuccess
            ? Ok(MapDetailResponse(result.Value!))
            : ToErrorResult(result);
    }

    /// <summary>
    /// Reads the raw HTTP request body enforcing the configured maximum payload byte limit before JSON parsing.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the read.</param>
    /// <returns>A tuple of the UTF-8 string and whether the payload exceeded the byte limit.</returns>
    private async Task<(string RawJson, bool ExceededLimit)> ReadBoundedBodyAsync(CancellationToken cancellationToken)
    {
        var maxBytes = options.Value.MaxSubmittedManifestBytes;
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;

        while (true)
        {
            var read = await Request.Body.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                return (string.Empty, true);
            }

            memory.Write(buffer, 0, read);
        }

        return (Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length), false);
    }

    /// <summary>
    /// Produces an HTTP 413 Payload Too Large Problem Details response carrying the canonical error code.
    /// </summary>
    /// <returns>An <see cref="IActionResult"/> representing HTTP 413.</returns>
    private IActionResult CreatePayloadTooLargeProblem()
    {
        var problem = new ProblemDetails
        {
            Title = "Manifest payload exceeds maximum allowed size.",
            Detail = $"Submitted manifest payload exceeds maximum allowed size of {options.Value.MaxSubmittedManifestBytes} bytes.",
            Status = StatusCodes.Status413PayloadTooLarge,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["errorCode"] = "MANIFEST_PAYLOAD_TOO_LARGE";
        return StatusCode(StatusCodes.Status413PayloadTooLarge, problem);
    }

    /// <summary>
    /// Maps a failed <see cref="ApplicationResult{T}"/> into a consistent Problem Details or ValidationProblemDetails response.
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
                title: "Manifest resource not found.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(
                title: "Manifest conflict.",
                detail: result.ErrorMessage,
                statusCode: StatusCodes.Status409Conflict),
            _ => Problem(
                title: "An unexpected error occurred.",
                statusCode: StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Builds an HTTP 400 <see cref="ValidationProblemDetails"/> carrying structured error codes in extensions.
    /// </summary>
    /// <typeparam name="T">The result payload type.</typeparam>
    /// <param name="result">The failed validation result.</param>
    /// <returns>An HTTP 400 Bad Request result.</returns>
    private IActionResult CreateValidationProblemResult<T>(ApplicationResult<T> result)
    {
        var problem = new ValidationProblemDetails
        {
            Title = "One or more custom manifest validation errors occurred.",
            Detail = result.ErrorMessage,
            Status = StatusCodes.Status400BadRequest,
            Instance = HttpContext.Request.Path
        };

        foreach (var group in result.ValidationErrors.GroupBy(static e => e.Field, StringComparer.Ordinal))
        {
            problem.Errors[group.Key] = group.Select(static e => $"{e.Code}: {e.Message}").ToArray();
        }

        problem.Extensions["validationErrors"] = result.ValidationErrors
            .Select(static e => new ManifestValidationErrorResponse(e.Code, e.Field, e.Message))
            .ToArray();

        return BadRequest(problem);
    }

    /// <summary>
    /// Maps a domain registration aggregate to a summary HTTP DTO.
    /// </summary>
    /// <param name="registration">The domain registration.</param>
    /// <returns>The summary DTO.</returns>
    private static ManifestSummaryResponse MapSummaryResponse(CustomActionManifestRegistration registration)
    {
        var latest = registration.LatestVersion;
        return new ManifestSummaryResponse(
            registration.ManifestId,
            registration.CurrentVersion,
            registration.SchemaVersion,
            registration.DisplayName,
            registration.Description,
            registration.Publisher,
            registration.Status,
            latest.Package.PackageId,
            latest.Package.DistributionType,
            latest.Package.ExecutionTarget,
            latest.Actions.Count,
            registration.Versions.Count,
            registration.ConcurrencyVersion,
            registration.CreatedAtUtc,
            registration.UpdatedAtUtc);
    }

    /// <summary>
    /// Maps a domain registration aggregate to a detailed HTTP DTO.
    /// </summary>
    /// <param name="registration">The domain registration.</param>
    /// <returns>The detail DTO.</returns>
    private static ManifestDetailResponse MapDetailResponse(CustomActionManifestRegistration registration)
    {
        return new ManifestDetailResponse(
            registration.ManifestId,
            registration.OwnerScope,
            registration.CurrentVersion,
            registration.SchemaVersion,
            registration.DisplayName,
            registration.Description,
            registration.Publisher,
            registration.Status,
            registration.ConcurrencyVersion,
            registration.CreatedAtUtc,
            registration.UpdatedAtUtc,
            registration.DeactivatedAtUtc,
            registration.RemovedAtUtc,
            registration.Versions.Count,
            MapVersionDetailResponse(registration.LatestVersion));
    }

    /// <summary>
    /// Maps an immutable domain manifest version to a version summary DTO.
    /// </summary>
    /// <param name="version">The domain version.</param>
    /// <returns>The version summary DTO.</returns>
    private static ManifestVersionSummaryResponse MapVersionSummaryResponse(RegisteredManifestVersion version)
    {
        return new ManifestVersionSummaryResponse(
            version.ManifestId,
            version.Version,
            version.SchemaVersion,
            version.ValidatedByRootManifestVersion,
            version.Package.PackageId,
            version.Package.Version,
            version.Package.DistributionType,
            version.Actions.Count,
            version.RegisteredAtUtc,
            version.RegisteredBy);
    }

    /// <summary>
    /// Maps an immutable domain manifest version to a full version detail DTO including verbatim JSON.
    /// </summary>
    /// <param name="version">The domain version.</param>
    /// <returns>The version detail DTO.</returns>
    private static ManifestVersionDetailResponse MapVersionDetailResponse(RegisteredManifestVersion version)
    {
        var package = new ManifestPackageResponse(
            version.Package.PackageId,
            version.Package.Version,
            version.Package.DistributionType,
            version.Package.Runtime,
            version.Package.ExecutionTarget,
            version.Package.SupportedPlatforms,
            version.Package.EntrypointKind,
            version.Package.EntrypointTarget,
            version.Package.ToolCommand,
            version.Package.Sha256,
            version.Package.ImplementationLanguage,
            version.Package.RequiredRuntimeVersion,
            version.Package.SourceUrl,
            version.Package.PublisherSignature,
            version.Package.RequiresUserApprovalToInstall);

        var actions = version.Actions
            .Select(static a => new ManifestActionSummaryResponse(
                a.Id,
                a.DisplayName,
                a.Description,
                a.Category,
                a.IntegrationFamily,
                a.ExecutionTarget,
                a.Capabilities,
                a.Deprecation?.IsDeprecated ?? false,
                a.Inputs.Count,
                a.Outputs.Count,
                a.Inputs.Select(static p => new ManifestParameterResponse(p.Name, p.Type, p.Required, p.Description, p.DefaultValueJson, p.AllowedValuesJson, p.Sensitive,
                    p.NumericConstraints is null ? null : new ManifestNumericConstraintsResponse(p.NumericConstraints.Minimum, p.NumericConstraints.Maximum, p.NumericConstraints.ExclusiveMinimum, p.NumericConstraints.ExclusiveMaximum, p.NumericConstraints.MultipleOf),
                    p.StringConstraints is null ? null : new ManifestStringConstraintsResponse(p.StringConstraints.MinLength, p.StringConstraints.MaxLength, p.StringConstraints.Format, p.StringConstraints.Prefix, p.StringConstraints.Suffix, p.StringConstraints.Regex))).ToArray(),
                a.Outputs.Select(static o => new ManifestOutputResponse(o.Name, o.Type, o.Description, o.Nullable)).ToArray(),
                a.Deprecation?.Message))
            .ToArray();

        return new ManifestVersionDetailResponse(
            version.ManifestId,
            version.Version,
            version.SchemaVersion,
            version.Format,
            version.ValidatedByRootManifestVersion,
            version.DisplayName,
            version.Description,
            version.Publisher,
            package,
            actions,
            version.RegisteredAtUtc,
            version.RegisteredBy,
            version.RawManifestJson,
            new ManifestCompatibilityResponse(version.Compatibility.MinServerVersion, version.Compatibility.MaxServerVersion, version.Compatibility.RequiredServerApiVersion, version.Compatibility.SupportedPlatforms),
            version.Dependencies.Select(static d => new ManifestDependencyResponse(d.Id, d.VersionRange, d.Required)).ToArray(),
            version.Deprecation?.Message);
    }
}
