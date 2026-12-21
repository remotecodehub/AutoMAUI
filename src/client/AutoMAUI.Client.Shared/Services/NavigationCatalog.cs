using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Supplies the categorized navigation structure and route-protection metadata for the AutoMAUI client shell.
/// </summary>
public sealed class NavigationCatalog : INavigationCatalog
{
    /// <summary>
    /// Static categorized navigation groups covering all implemented client routes.
    /// </summary>
    private static readonly IReadOnlyList<NavigationGroup> CatalogGroups =
    [
        new(
            Id: "overview",
            Title: "Overview",
            Icon: Icons.Material.Filled.Dashboard,
            ExpandedByDefault: true,
            Items:
            [
                new(
                    Title: "Overview",
                    Href: "/",
                    Icon: Icons.Material.Filled.Dashboard,
                    Match: NavLinkMatch.All,
                    Description: "AutoMAUI application overview and client host summary",
                    RequiresAuthentication: false),
                new(
                    Title: "Setup Status",
                    Href: "/setup-status",
                    Icon: Icons.Material.Filled.Checklist,
                    Match: NavLinkMatch.Prefix,
                    Description: "Live Server progressive setup checklist and configuration readiness",
                    RequiresAuthentication: true)
            ]),
        new(
            Id: "account-security",
            Title: "Account & Security",
            Icon: Icons.Material.Filled.Security,
            ExpandedByDefault: false,
            Items:
            [
                new(
                    Title: "Account",
                    Href: "/account",
                    Icon: Icons.Material.Filled.ManageAccounts,
                    Match: NavLinkMatch.Prefix,
                    Description: "Sign in, mandatory password change, 2FA, and password recovery",
                    RequiresAuthentication: false),
                new(
                    Title: "API Keys",
                    Href: "/api-keys",
                    Icon: Icons.Material.Filled.VpnKey,
                    Match: NavLinkMatch.Prefix,
                    Description: "Manage scoped hashed API keys for automation clients",
                    RequiresAuthentication: true)
            ]),
        new(
            Id: "inference-providers",
            Title: "Inference & Providers",
            Icon: Icons.Material.Filled.Hub,
            ExpandedByDefault: true,
            Items:
            [
                new(
                    Title: "Provider Profiles",
                    Href: "/provider-profiles",
                    Icon: Icons.Material.Filled.SwitchAccount,
                    Match: NavLinkMatch.Prefix,
                    Description: "Manage multiple compute provider profiles including Google Colab accounts",
                    RequiresAuthentication: true),
                new(
                    Title: "Provisioning",
                    Href: "/setup",
                    Icon: Icons.Material.Filled.Tune,
                    Match: NavLinkMatch.Prefix,
                    Description: "Configure server, select provider profile, and provision inference runtimes",
                    RequiresAuthentication: true),
                new(
                    Title: "GPU Instances",
                    Href: "/instances",
                    Icon: Icons.Material.Filled.Memory,
                    Match: NavLinkMatch.Prefix,
                    Description: "Monitor provisioned GPU/Colab instances, status, and aggregate health checks",
                    RequiresAuthentication: true),
                new(
                    Title: "Models",
                    Href: "/models",
                    Icon: Icons.Material.Filled.Storage,
                    Match: NavLinkMatch.Prefix,
                    Description: "Server-owned GGUF model discovery, configuration, and downloads",
                    RequiresAuthentication: true),
                new(
                    Title: "Self-Hosted AI",
                    Href: "/self-hosted",
                    Icon: Icons.Material.Filled.Dns,
                    Match: NavLinkMatch.Prefix,
                    Description: "Connect self-hosted OpenAI-compatible inference servers (llama.cpp, vLLM, LM Studio, Ollama)",
                    RequiresAuthentication: true),
                new(
                    Title: "Inference Chat",
                    Href: "/inference-chat",
                    Icon: Icons.Material.Filled.Chat,
                    Match: NavLinkMatch.Prefix,
                    Description: "Send operational test prompts to the configured inference model",
                    RequiresAuthentication: true)
            ]),
        new(
            Id: "automation",
            Title: "Automation",
            Icon: Icons.Material.Filled.AccountTree,
            ExpandedByDefault: false,
            Items:
            [
                new(
                    Title: "Workflows",
                    Href: "/workflows",
                    Icon: Icons.Material.Filled.AccountTree,
                    Match: NavLinkMatch.Prefix,
                    Description: "Browse, inspect, create, and update Elsa-aligned workflow definitions",
                    RequiresAuthentication: true),
                new(
                    Title: "Action Manifests",
                    Href: "/manifests",
                    Icon: Icons.Material.Filled.Inventory2,
                    Match: NavLinkMatch.Prefix,
                    Description: "Discover the public manifest and inspect Server-registered action packages",
                    RequiresAuthentication: true)
            ]),
        new(
            Id: "system",
            Title: "System",
            Icon: Icons.Material.Filled.Settings,
            ExpandedByDefault: false,
            Items:
            [
                new(
                    Title: "Server Status",
                    Href: "/server-status",
                    Icon: Icons.Material.Filled.CloudDone,
                    Match: NavLinkMatch.Prefix,
                    Description: "AutoMAUI Server connectivity diagnostics, health status, and local bridge",
                    RequiresAuthentication: false),
                new(
                    Title: "About",
                    Href: "/about",
                    Icon: Icons.Material.Filled.Info,
                    Match: NavLinkMatch.Prefix,
                    Description: "Client architecture, host runtime details, and theme foundation",
                    RequiresAuthentication: false),
                new(
                    Title: "Server Admin",
                    Href: "/admin",
                    Icon: Icons.Material.Filled.AdminPanelSettings,
                    Match: NavLinkMatch.Prefix,
                    Description: "Root-only Server Administration",
                    RequiresAuthentication: true,
                    RequiresRoot: true,
                    TestId: "nav-admin-link")
            ])
    ];

    /// <summary>
    /// Flat list of all standard (non-Root-only) navigation items derived from <see cref="CatalogGroups"/>.
    /// </summary>
    private static readonly IReadOnlyList<NavigationItem> StandardItems =
        CatalogGroups
            .SelectMany(static g => g.Items)
            .Where(static i => !i.RequiresRoot)
            .ToArray();

    /// <summary>
    /// All navigation items including Root-only entries for route-protection lookup.
    /// </summary>
    private static readonly IReadOnlyList<NavigationItem> AllItems =
        CatalogGroups
            .SelectMany(static g => g.Items)
            .ToArray();

    /// <inheritdoc />
    public IReadOnlyList<NavigationItem> PrimaryItems => StandardItems;

    /// <inheritdoc />
    public IReadOnlyList<NavigationGroup> Groups => CatalogGroups;

    /// <inheritdoc />
    public bool IsProtectedRoute(string? relativePath)
    {
        var item = MatchRoute(relativePath);
        return item?.RequiresAuthentication ?? false;
    }

    /// <inheritdoc />
    public bool IsRootOnlyRoute(string? relativePath)
    {
        var item = MatchRoute(relativePath);
        return item?.RequiresRoot ?? false;
    }

    /// <summary>
    /// Matches a relative path against registered <see cref="NavigationItem"/> entries,
    /// preferring exact matches and longest-prefix matches.
    /// </summary>
    private static NavigationItem? MatchRoute(string? relativePath)
    {
        var normalized = NormalizePath(relativePath);
        NavigationItem? bestPrefix = null;

        foreach (var item in AllItems)
        {
            var href = NormalizePath(item.Href);
            if (string.Equals(normalized, href, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }

            if (item.Match == NavLinkMatch.Prefix &&
                href != "/" &&
                normalized.StartsWith(href + "/", StringComparison.OrdinalIgnoreCase))
            {
                if (bestPrefix is null || href.Length > bestPrefix.Href.Length)
                {
                    bestPrefix = item;
                }
            }
        }

        return bestPrefix;
    }

    /// <summary>Normalizes a relative path or URI to a leading-slash lowercase path without query/fragment.</summary>
    private static string NormalizePath(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return "/";
        }

        var value = relativePath.Trim();
        var queryIdx = value.IndexOfAny(['?', '#']);
        if (queryIdx >= 0)
        {
            value = value[..queryIdx];
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var abs))
        {
            value = abs.AbsolutePath;
        }

        value = "/" + value.Trim('/');
        return value.Length == 0 ? "/" : value;
    }
}
