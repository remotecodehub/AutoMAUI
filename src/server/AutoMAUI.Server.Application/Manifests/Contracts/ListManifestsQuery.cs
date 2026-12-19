using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Query parameters for filtering and paginating registered custom action manifests.
/// </summary>
/// <param name="Page">The 1-based page number (default 1).</param>
/// <param name="PageSize">The maximum items per page (1-100, default 20).</param>
/// <param name="Status">Optional lifecycle status filter.</param>
/// <param name="IntegrationFamily">Optional integration family filter.</param>
/// <param name="DistributionType">Optional package distribution type filter.</param>
/// <param name="Search">Optional case-insensitive substring search across manifestId, displayName, description, or publisher.</param>
/// <param name="IncludeRemoved">Whether removed manifests should be included (default <see langword="false"/>).</param>
public sealed record ListManifestsQuery(
    int Page = 1,
    int PageSize = 20,
    ManifestLifecycleStatus? Status = null,
    string? IntegrationFamily = null,
    string? DistributionType = null,
    string? Search = null,
    bool IncludeRemoved = false);
