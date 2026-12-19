using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Supplies the primary navigation items for the AutoMAUI client shell.
/// </summary>
public sealed class NavigationCatalog : INavigationCatalog
{
    /// <summary>
    /// Static list of implemented primary navigation destinations.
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
            Title: "Workflows",
            Href: "/workflows",
            Icon: Icons.Material.Filled.AccountTree,
            Match: NavLinkMatch.Prefix,
            Description: "Browse, inspect, create, and update persisted workflow definitions"),
        new(
            Title: "Server Status",
            Href: "/server-status",
            Icon: Icons.Material.Filled.CloudDone,
            Match: NavLinkMatch.Prefix,
            Description: "AutoMAUI Server connectivity diagnostics and health status"),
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
