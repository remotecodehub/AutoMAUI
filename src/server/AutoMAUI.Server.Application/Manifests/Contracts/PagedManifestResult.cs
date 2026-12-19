using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Application.Manifests.Contracts;

/// <summary>
/// Represents a paginated slice of registered custom action manifests.
/// </summary>
/// <param name="Items">The registrations on the requested page.</param>
/// <param name="TotalCount">The total matching registration count across all pages.</param>
/// <param name="Page">The 1-based page number returned.</param>
/// <param name="PageSize">The page size applied.</param>
public sealed record PagedManifestResult(
    IReadOnlyList<CustomActionManifestRegistration> Items,
    int TotalCount,
    int Page,
    int PageSize);
