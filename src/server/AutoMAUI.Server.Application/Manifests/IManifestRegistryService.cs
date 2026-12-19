using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests;

/// <summary>
/// Application service orchestrating custom action manifest validation, registration, version history, and lifecycle management.
/// </summary>
public interface IManifestRegistryService
{
    /// <summary>
    /// Validates a candidate custom action manifest without persisting it.
    /// </summary>
    /// <param name="command">The validation command containing the raw manifest JSON.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The structured validation result including schema provenance.</returns>
    Task<ParsedManifestValidationResult> ValidateAsync(
        ValidateManifestCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates and registers a new custom action manifest with its initial immutable version.
    /// </summary>
    /// <param name="command">The registration command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created registration or structured error.</returns>
    Task<ApplicationResult<CustomActionManifestRegistration>> RegisterAsync(
        RegisterManifestCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists registered custom action manifests matching the filter and pagination parameters in the current owner scope.
    /// </summary>
    /// <param name="query">The pagination and filter parameters.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A paginated slice of manifest registrations.</returns>
    Task<PagedManifestResult> ListAsync(
        ListManifestsQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a registered custom action manifest by its stable identifier in the current owner scope.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the registration or not-found failure.</returns>
    Task<ApplicationResult<CustomActionManifestRegistration>> GetByIdAsync(
        string manifestId,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the immutable version history for a registered manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="includeRemoved">Whether versions of a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the ordered versions or not-found failure.</returns>
    Task<ApplicationResult<IReadOnlyList<RegisteredManifestVersion>>> GetVersionsAsync(
        string manifestId,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a specific immutable version of a registered manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="version">The exact SemVer 2.0.0 version string.</param>
    /// <param name="includeRemoved">Whether versions of a removed manifest may be returned.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the version or not-found failure.</returns>
    Task<ApplicationResult<RegisteredManifestVersion>> GetVersionAsync(
        string manifestId,
        string version,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers a new strictly higher immutable version under an existing manifest identity.
    /// </summary>
    /// <param name="command">The update command containing the target manifest identifier and new manifest JSON.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated registration or error details.</returns>
    Task<ApplicationResult<CustomActionManifestRegistration>> UpdateAsync(
        UpdateManifestCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deactivates an active manifest registration while preserving all versions and audit history.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency token.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the deactivated registration or error details.</returns>
    Task<ApplicationResult<CustomActionManifestRegistration>> DeactivateAsync(
        string manifestId,
        int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a manifest from active registry visibility while preserving historical versions and audit records.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="expectedConcurrencyVersion">Optional optimistic concurrency token.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the removed registration or error details.</returns>
    Task<ApplicationResult<CustomActionManifestRegistration>> RemoveAsync(
        string manifestId,
        int? expectedConcurrencyVersion = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves package registration and host execution availability metadata for a manifest.
    /// </summary>
    /// <param name="manifestId">The stable manifest identifier.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the availability metadata or not-found failure.</returns>
    Task<ApplicationResult<ManifestPackageAvailability>> GetAvailabilityAsync(
        string manifestId,
        CancellationToken cancellationToken = default);
}
