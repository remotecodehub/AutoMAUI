using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Ports;

/// <summary>
/// Persistence port for registered custom action manifests, immutable versions, action lookups, and audit records.
/// </summary>
public interface IManifestRegistryRepository
{
    /// <summary>
    /// Retrieves a manifest registration and its immutable versions by stable manifest identifier within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="includeRemoved">Whether removed registrations should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching registration, or <see langword="null"/> if not found.</returns>
    Task<CustomActionManifestRegistration?> GetByManifestIdAsync(
        string manifestId,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a specific immutable version of a manifest within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="version">The exact SemVer 2.0.0 version string.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The matching immutable version, or <see langword="null"/> if not found.</returns>
    Task<RegisteredManifestVersion?> GetVersionAsync(
        string manifestId,
        string version,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all immutable versions for a manifest ordered by ascending SemVer 2.0.0 precedence.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="includeRemoved">Whether versions of removed manifests should be returned.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The ordered version list, or <see langword="null"/> if the manifest does not exist in scope.</returns>
    Task<IReadOnlyList<RegisteredManifestVersion>?> GetVersionsAsync(
        string manifestId,
        string ownerScope,
        bool includeRemoved = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists manifests matching the specified filter and pagination parameters within an owner scope.
    /// </summary>
    /// <param name="query">The pagination and filtering criteria.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>A paginated result slice.</returns>
    Task<PagedManifestResult> ListAsync(
        ListManifestsQuery query,
        string ownerScope,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a manifest identifier already exists (in any lifecycle state) within the specified owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns><see langword="true"/> if the identifier is already registered in scope.</returns>
    Task<bool> ExistsAsync(
        string manifestId,
        string ownerScope,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a new manifest registration, its initial version, indexed actions, and initial audit entry transactionally.
    /// </summary>
    /// <param name="registration">The new manifest registration.</param>
    /// <param name="auditEntry">The registration audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task AddAsync(
        CustomActionManifestRegistration registration,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a new immutable version and updates registration metadata transactionally with optimistic concurrency validation.
    /// </summary>
    /// <param name="registration">The updated manifest registration.</param>
    /// <param name="newVersion">The new immutable version to append.</param>
    /// <param name="expectedConcurrencyVersion">The expected prior concurrency version.</param>
    /// <param name="auditEntry">The version update audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task AddVersionAsync(
        CustomActionManifestRegistration registration,
        RegisteredManifestVersion newVersion,
        int expectedConcurrencyVersion,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists a lifecycle status transition (deactivation or removal) and audit entry transactionally.
    /// </summary>
    /// <param name="registration">The updated manifest registration.</param>
    /// <param name="expectedConcurrencyVersion">The expected prior concurrency version.</param>
    /// <param name="auditEntry">The lifecycle audit entry.</param>
    /// <param name="cancellationToken">A token that cancels the persistence operation.</param>
    /// <returns>A task representing the asynchronous persistence operation.</returns>
    Task UpdateLifecycleAsync(
        CustomActionManifestRegistration registration,
        int expectedConcurrencyVersion,
        ManifestAuditEntry auditEntry,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the audit history for a manifest within an owner scope.
    /// </summary>
    /// <param name="manifestId">The normalized manifest identifier.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The ordered list of audit entries.</returns>
    Task<IReadOnlyList<ManifestAuditEntry>> GetAuditHistoryAsync(
        string manifestId,
        string ownerScope,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a registered custom action by action identifier and optional manifest version within an owner scope.
    /// </summary>
    /// <param name="actionId">The stable custom action identifier.</param>
    /// <param name="manifestVersion">Optional exact manifest version; when omitted, resolves against the latest version.</param>
    /// <param name="ownerScope">The normalized owner/tenant scope.</param>
    /// <param name="cancellationToken">A token that cancels the query.</param>
    /// <returns>The lookup result if found; otherwise <see langword="null"/>.</returns>
    Task<CustomActionLookupResult?> FindActionAsync(
        string actionId,
        string? manifestVersion,
        string ownerScope,
        CancellationToken cancellationToken = default);
}
