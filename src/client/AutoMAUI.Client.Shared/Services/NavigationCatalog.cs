using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Supplies the Stage 01 primary navigation items for the AutoMAUI client shell.
/// </summary>
public sealed class NavigationCatalog : INavigationCatalog
{
    /// <summary>
    /// Static list of primary navigation destinations available in Stage 01.
    /// </summary>
    private static readonly IReadOnlyList<NavigationItem> Items =
    [
        new(
            Title: "Overview",
            Href: "/",
            Icon: Icons.Material.Filled.Dashboard,
            Match: NavLinkMatch.All,
            Description: "AutoMAUI application overview and client host summary"),
        new(
            Title: "About",
            Href: "/about",
            Icon: Icons.Material.Filled.Info,
            Match: NavLinkMatch.Prefix,
            Description: "Client architecture, host runtime details, and theme foundation")
    ];

    /// <inheritdoc />
    public IReadOnlyList<NavigationItem> PrimaryItems => Items;
}
