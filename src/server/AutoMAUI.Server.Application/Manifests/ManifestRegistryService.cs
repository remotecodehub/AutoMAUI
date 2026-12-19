using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Manifests;

/// <summary>
/// Implements custom action manifest validation, registration, version-aware updates, lifecycle transitions,
/// ownership isolation, and package availability reporting.
/// </summary>
/// <param name="repository">The persistence port for manifest registrations and audit logs.</param>
/// <param name="validator">The public-contract custom manifest validator.</param>
/// <param name="ownerContext">The ownership and actor context boundary.</param>
/// <param name="executionPolicy">The execution policy distinguishing registration from installation and authorization.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
public sealed class ManifestRegistryService(
    IManifestRegistryRepository repository,
    ICustomManifestValidator validator,
    IManifestOwnerContext ownerContext,
    ICustomActionExecutionPolicy executionPolicy,
    TimeProvider timeProvider) : IManifestRegistryService
{
    /// <summary>
    /// Validates a candidate custom action manifest without persisting it.
    /// </summary>
    /// <param name="command">The validation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The validation outcome and schema provenance.</returns>
    public Task<ParsedManifestValidationResult> ValidateAsync(
        ValidateManifestCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return validator.ValidateAsync(command.RawManifestJson ?? string.Empty, cancellationToken);
    }

    /// <summary>
    /// Validates and registers a new custom action manifest with its initial immutable version.
    /// </summary>
    /// <param name="command">The registration command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created registration or failure details.</returns>
    public async Task<ApplicationResult<CustomActionManifestRegistration>> RegisterAsync(
        RegisterManifestCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validationResult = await validator.ValidateAsync(command.RawManifestJson ?? string.Empty, cancellationToken);
        if (!validationResult.Validation.IsValid || validationResult.Document is null)
        {
            return ApplicationResult<CustomActionManifestRegistration>.ValidationFailed(
                "Custom action manifest failed validation against the public manifest contract.",
                MapValidationErrors(validationResult.Validation.Errors));
        }

        var doc = validationResult.Document;
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var actor = ownerContext.GetCurrentActor();
        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(doc.ManifestId);

        if (await repository.ExistsAsync(normalizedId, ownerScope, cancellationToken))
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(
                $"Manifest '{normalizedId}' is already registered in the current ownership scope. Use PUT to register a newer version.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var registration = CustomActionManifestRegistration.Create(
            normalizedId,
            ownerScope,
            doc.Version,
            doc.SchemaVersion,
            doc.Format,
            doc.DisplayName,
            doc.Description,
            doc.Publisher,
            doc.License,
            doc.HomepageUrl,
            doc.Package,
            doc.Compatibility,
            doc.Dependencies,
            doc.Actions,
            doc.Deprecation,
            doc.RawManifestJson,
            validationResult.Validation.RootManifestVersionUsed ?? "unknown",
            utcNow,
            actor);

        var auditEntry = new ManifestAuditEntry(
            Guid.NewGuid(),
            registration.Id,
            registration.ManifestId,
            registration.OwnerScope,
            "Registered",
            registration.CurrentVersion,
            actor,
            utcNow,
            $"Registered version {registration.CurrentVersion} using schema {registration.SchemaVersion} ({validationResult.SchemaSource}).");

        try
        {
            await repository.AddAsync(registration, auditEntry, cancellationToken);
        }
        catch (ManifestConflictException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        return ApplicationResult<CustomActionManifestRegistration>.Success(registration);
    }

    /// <summary>
    /// Lists registered manifests matching pagination and filtering parameters in the current owner scope.
    /// </summary>
    /// <param name="query">The pagination and filter parameters.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A paginated slice of manifest registrations.</returns>
    public Task<PagedManifestResult> ListAsync(
        ListManifestsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var normalizedQuery = query with
        {
            Page = Math.Max(1, query.Page),
            PageSize = Math.Clamp(query.PageSize, 1, 100)
        };

        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        return repository.ListAsync(normalizedQuery, ownerScope, cancellationToken);
    }

    /// <summary>
    /// Retrieves a registered manifest by its stable identifier in the current owner scope.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the registration or not-found failure.</returns>
    public async Task<ApplicationResult<CustomActionManifestRegistration>> GetByIdAsync(
        string manifestId,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound("Manifest was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var registration = await repository.GetByManifestIdAsync(normalizedId, ownerScope, includeRemoved, cancellationToken);

        return registration is null
            ? ApplicationResult<CustomActionManifestRegistration>.NotFound($"Manifest '{normalizedId}' was not found.")
            : ApplicationResult<CustomActionManifestRegistration>.Success(registration);
    }

    /// <summary>
    /// Retrieves the immutable version history for a registered manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the ordered versions or not-found failure.</returns>
    public async Task<ApplicationResult<IReadOnlyList<RegisteredManifestVersion>>> GetVersionsAsync(
        string manifestId,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            return ApplicationResult<IReadOnlyList<RegisteredManifestVersion>>.NotFound("Manifest was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var versions = await repository.GetVersionsAsync(normalizedId, ownerScope, includeRemoved, cancellationToken);

        return versions is null
            ? ApplicationResult<IReadOnlyList<RegisteredManifestVersion>>.NotFound($"Manifest '{normalizedId}' was not found.")
            : ApplicationResult<IReadOnlyList<RegisteredManifestVersion>>.Success(versions);
    }

    /// <summary>
    /// Retrieves a specific immutable version of a registered manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="version">The exact SemVer 2.0.0 version string.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the version or not-found failure.</returns>
    public async Task<ApplicationResult<RegisteredManifestVersion>> GetVersionAsync(
        string manifestId,
        string version,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId) || string.IsNullOrWhiteSpace(version))
        {
            return ApplicationResult<RegisteredManifestVersion>.NotFound("Manifest version was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var found = await repository.GetVersionAsync(normalizedId, version.Trim(), ownerScope, includeRemoved, cancellationToken);

        return found is null
            ? ApplicationResult<RegisteredManifestVersion>.NotFound(
                $"Version '{version.Trim()}' of manifest '{normalizedId}' was not found.")
            : ApplicationResult<RegisteredManifestVersion>.Success(found);
    }

    /// <summary>
    /// Validates and registers a new strictly higher immutable version under an existing manifest identity.
    /// </summary>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated registration or failure details.</returns>
    public async Task<ApplicationResult<CustomActionManifestRegistration>> UpdateAsync(
        UpdateManifestCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.ManifestId))
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound("Manifest was not found.");
        }

        var validationResult = await validator.ValidateAsync(command.RawManifestJson ?? string.Empty, cancellationToken);
        if (!validationResult.Validation.IsValid || validationResult.Document is null)
        {
            return ApplicationResult<CustomActionManifestRegistration>.ValidationFailed(
                "Custom action manifest failed validation against the public manifest contract.",
                MapValidationErrors(validationResult.Validation.Errors));
        }

        var targetId = CustomActionManifestRegistration.NormalizeManifestId(command.ManifestId);
        var doc = validationResult.Document;
        var submittedId = CustomActionManifestRegistration.NormalizeManifestId(doc.ManifestId);

        if (!string.Equals(targetId, submittedId, StringComparison.Ordinal))
        {
            return ApplicationResult<CustomActionManifestRegistration>.ValidationFailed(
                "Manifest identifier mismatch.",
                [
                    new WorkflowValidationError(
                        "MANIFEST_INVALID_IDENTIFIER",
                        "manifestId",
                        $"Submitted manifestId '{submittedId}' does not match route manifestId '{targetId}'.")
                ]);
        }

        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var existing = await repository.GetByManifestIdAsync(targetId, ownerScope, includeRemoved: true, cancellationToken);
        if (existing is null)
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound($"Manifest '{targetId}' was not found.");
        }

        if (existing.Status == ManifestLifecycleStatus.Removed)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(
                $"Manifest '{targetId}' has been removed and cannot accept new versions.");
        }

        var expectedConcurrency = command.ExpectedConcurrencyVersion ?? existing.ConcurrencyVersion;
        if (command.ExpectedConcurrencyVersion.HasValue &&
            command.ExpectedConcurrencyVersion.Value != existing.ConcurrencyVersion)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(
                $"Manifest '{targetId}' concurrency version is {existing.ConcurrencyVersion}, not {command.ExpectedConcurrencyVersion.Value}.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var actor = ownerContext.GetCurrentActor();

        RegisteredManifestVersion newVersion;
        try
        {
            newVersion = existing.RegisterNewVersion(
                submittedId,
                doc.Version,
                doc.SchemaVersion,
                doc.Format,
                doc.DisplayName,
                doc.Description,
                doc.Publisher,
                doc.License,
                doc.HomepageUrl,
                doc.Package,
                doc.Compatibility,
                doc.Dependencies,
                doc.Actions,
                doc.Deprecation,
                doc.RawManifestJson,
                validationResult.Validation.RootManifestVersionUsed ?? "unknown",
                utcNow,
                actor);
        }
        catch (ManifestDomainException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        var auditEntry = new ManifestAuditEntry(
            Guid.NewGuid(),
            existing.Id,
            existing.ManifestId,
            existing.OwnerScope,
            "VersionAdded",
            newVersion.Version,
            actor,
            utcNow,
            $"Registered immutable version {newVersion.Version} (status preserved as {existing.Status}).");

        try
        {
            await repository.AddVersionAsync(existing, newVersion, expectedConcurrency, auditEntry, cancellationToken);
        }
        catch (ManifestConflictException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        return ApplicationResult<CustomActionManifestRegistration>.Success(existing);
    }

    /// <summary>
    /// Deactivates an active manifest registration while preserving immutable version history and audit metadata.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency token.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the deactivated registration or failure details.</returns>
    public async Task<ApplicationResult<CustomActionManifestRegistration>> DeactivateAsync(
        string manifestId,
        int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound("Manifest was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var existing = await repository.GetByManifestIdAsync(normalizedId, ownerScope, includeRemoved: true, cancellationToken);
        if (existing is null)
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound($"Manifest '{normalizedId}' was not found.");
        }

        var priorConcurrency = expectedConcurrencyVersion ?? existing.ConcurrencyVersion;
        if (expectedConcurrencyVersion.HasValue && expectedConcurrencyVersion.Value != existing.ConcurrencyVersion)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(
                $"Manifest '{normalizedId}' concurrency version is {existing.ConcurrencyVersion}, not {expectedConcurrencyVersion.Value}.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var actor = ownerContext.GetCurrentActor();

        try
        {
            existing.Deactivate(utcNow);
        }
        catch (ManifestDomainException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        var auditEntry = new ManifestAuditEntry(
            Guid.NewGuid(),
            existing.Id,
            existing.ManifestId,
            existing.OwnerScope,
            "Deactivated",
            existing.CurrentVersion,
            actor,
            utcNow,
            "Manifest deactivated; historical versions preserved.");

        try
        {
            await repository.UpdateLifecycleAsync(existing, priorConcurrency, auditEntry, cancellationToken);
        }
        catch (ManifestConflictException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        return ApplicationResult<CustomActionManifestRegistration>.Success(existing);
    }

    /// <summary>
    /// Removes a manifest from active registry visibility while preserving historical versions and audit records.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency token.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the removed registration or failure details.</returns>
    public async Task<ApplicationResult<CustomActionManifestRegistration>> RemoveAsync(
        string manifestId,
        int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound("Manifest was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var existing = await repository.GetByManifestIdAsync(normalizedId, ownerScope, includeRemoved: true, cancellationToken);
        if (existing is null)
        {
            return ApplicationResult<CustomActionManifestRegistration>.NotFound($"Manifest '{normalizedId}' was not found.");
        }

        var priorConcurrency = expectedConcurrencyVersion ?? existing.ConcurrencyVersion;
        if (expectedConcurrencyVersion.HasValue && expectedConcurrencyVersion.Value != existing.ConcurrencyVersion)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(
                $"Manifest '{normalizedId}' concurrency version is {existing.ConcurrencyVersion}, not {expectedConcurrencyVersion.Value}.");
        }

        var utcNow = timeProvider.GetUtcNow();
        var actor = ownerContext.GetCurrentActor();

        try
        {
            existing.Remove(utcNow);
        }
        catch (ManifestDomainException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        var auditEntry = new ManifestAuditEntry(
            Guid.NewGuid(),
            existing.Id,
            existing.ManifestId,
            existing.OwnerScope,
            "Removed",
            existing.CurrentVersion,
            actor,
            utcNow,
            "Manifest removed from active registry visibility; immutable version and audit history retained.");

        try
        {
            await repository.UpdateLifecycleAsync(existing, priorConcurrency, auditEntry, cancellationToken);
        }
        catch (ManifestConflictException ex)
        {
            return ApplicationResult<CustomActionManifestRegistration>.Conflict(ex.Message);
        }

        return ApplicationResult<CustomActionManifestRegistration>.Success(existing);
    }

    /// <summary>
    /// Retrieves package registration and host execution availability metadata for a manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing availability metadata or not-found failure.</returns>
    public async Task<ApplicationResult<ManifestPackageAvailability>> GetAvailabilityAsync(
        string manifestId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(manifestId))
        {
            return ApplicationResult<ManifestPackageAvailability>.NotFound("Manifest was not found.");
        }

        var normalizedId = CustomActionManifestRegistration.NormalizeManifestId(manifestId);
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());
        var existing = await repository.GetByManifestIdAsync(normalizedId, ownerScope, includeRemoved: false, cancellationToken);
        if (existing is null)
        {
            return ApplicationResult<ManifestPackageAvailability>.NotFound($"Manifest '{normalizedId}' was not found.");
        }

        var latest = existing.LatestVersion;
        var sampleAction = latest.Actions[0];
        var readiness = executionPolicy.Evaluate(existing, latest, sampleAction);

        var availability = new ManifestPackageAvailability(
            existing.ManifestId,
            existing.CurrentVersion,
            existing.Status,
            latest.Package.PackageId,
            latest.Package.Version,
            latest.Package.DistributionType,
            latest.Package.ExecutionTarget,
            IsManifestRegistered: true,
            IsManifestActive: existing.Status == ManifestLifecycleStatus.Active,
            IsPackageInstalledOnHost: readiness.IsPackageInstalled,
            IsExecutionAdapterAvailable: readiness.HasAuthorizedExecutionAdapter,
            IsAuthorizedForExecution: readiness.IsAuthorizedByServerPolicy,
            AvailabilityNote: readiness.BlockingReason
                ?? "Manifest is registered, active, installed, and authorized for execution.");

        return ApplicationResult<ManifestPackageAvailability>.Success(availability);
    }

    /// <summary>
    /// Maps manifest validation diagnostics to the existing <see cref="WorkflowValidationError"/> structure used by <see cref="ApplicationResult{T}"/>.
    /// </summary>
    /// <param name="errors">The manifest validation errors.</param>
    /// <returns>Mapped validation errors preserving exact public contract error codes.</returns>
    private static IReadOnlyList<WorkflowValidationError> MapValidationErrors(IReadOnlyList<ManifestValidationError> errors)
    {
        return errors
            .Select(static e => new WorkflowValidationError(e.Code, e.Field, e.Message))
            .ToArray();
    }
}
