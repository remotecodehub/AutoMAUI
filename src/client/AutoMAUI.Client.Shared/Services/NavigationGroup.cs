namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Describes a collapsible category of navigation entries rendered inside <c>MudNavMenu</c>.
/// </summary>
/// <param name="Id">Stable machine-readable category identifier used for state tracking and test selectors.</param>
/// <param name="Title">Display heading rendered by <c>MudNavGroup</c>.</param>
/// <param name="Icon">MudBlazor Material icon string shown beside the category title.</param>
/// <param name="Items">Ordered navigation destinations belonging to this category.</param>
/// <param name="ExpandedByDefault">Whether the group starts expanded on initial render.</param>
public sealed record NavigationGroup(
    string Id,
    string Title,
    string Icon,
    IReadOnlyList<NavigationItem> Items,
    bool ExpandedByDefault = false);
