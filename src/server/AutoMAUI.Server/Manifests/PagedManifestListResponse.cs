namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO representing a paginated list of registered custom action manifests.
/// </summary>
/// <param name="Items">The manifest summaries on the current page.</param>
/// <param name="TotalCount">The total matching manifest count across all pages.</param>
/// <param name="Page">The 1-based page number returned.</param>
/// <param name="PageSize">The page size applied.</param>
public sealed record PagedManifestListResponse(
    IReadOnlyList<ManifestSummaryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize);
