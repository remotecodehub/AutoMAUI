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
            Description: "Browse, inspect, create, and update Elsa-aligned workflow definitions"),
        new(
            Title: "Setup Wizard",
            Href: "/setup",
            Icon: Icons.Material.Filled.Tune,
            Match: NavLinkMatch.Prefix,
            Description: "Desktop initial setup for server, secrets, provider, model, and readiness"),
        new(
            Title: "GPU Instances",
            Href: "/instances",
            Icon: Icons.Material.Filled.Memory,
            Match: NavLinkMatch.Prefix,
            Description: "Monitor provisioned GPU inference instances and aggregate health checks"),
        new(
            Title: "Inference Chat",
            Href: "/inference-chat",
            Icon: Icons.Material.Filled.Chat,
            Match: NavLinkMatch.Prefix,
            Description: "Send operational test prompts to the configured inference model"),
        new(
            Title: "Server Status",
            Href: "/server-status",
            Icon: Icons.Material.Filled.CloudDone,
            Match: NavLinkMatch.Prefix,
            Description: "AutoMAUI Server connectivity diagnostics, health status, and local bridge"),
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
