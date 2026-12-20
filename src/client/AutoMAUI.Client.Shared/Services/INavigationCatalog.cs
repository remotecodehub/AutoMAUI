namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Provides the categorized navigation metadata and route-protection classification
/// exposed by the shared client shell.
/// </summary>
public interface INavigationCatalog
{
    /// <summary>
    /// Gets the flat ordered list of standard (non-Root-only) navigation items for backward compatibility.
    /// </summary>
    IReadOnlyList<NavigationItem> PrimaryItems { get; }

    /// <summary>
    /// Gets the categorized navigation groups rendered as expandable <c>MudNavGroup</c> sections.
    /// </summary>
    IReadOnlyList<NavigationGroup> Groups { get; }

    /// <summary>
    /// Returns <see langword="true"/> when the specified application path requires an authenticated interactive session.
    /// </summary>
    /// <param name="relativePath">Relative route path (with or without leading slash or query string).</param>
    bool IsProtectedRoute(string? relativePath);

    /// <summary>
    /// Returns <see langword="true"/> when the specified application path requires the <c>Root</c> role.
    /// </summary>
    /// <param name="relativePath">Relative route path (with or without leading slash or query string).</param>
    bool IsRootOnlyRoute(string? relativePath);
}
