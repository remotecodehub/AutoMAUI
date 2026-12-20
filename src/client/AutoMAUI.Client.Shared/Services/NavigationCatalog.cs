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
            Title: "Setup Status",
            Href: "/setup-status",
            Icon: Icons.Material.Filled.Checklist,
            Match: NavLinkMatch.Prefix,
            Description: "Live Server progressive setup checklist and configuration readiness"),
        new(
            Title: "Account",
            Href: "/account",
            Icon: Icons.Material.Filled.ManageAccounts,
            Match: NavLinkMatch.Prefix,
            Description: "Sign in, mandatory password change, 2FA, and password recovery"),
        new(
            Title: "API Keys",
            Href: "/api-keys",
            Icon: Icons.Material.Filled.VpnKey,
            Match: NavLinkMatch.Prefix,
            Description: "Manage scoped hashed API keys for automation clients"),
        new(
            Title: "Provider Profiles",
            Href: "/provider-profiles",
            Icon: Icons.Material.Filled.SwitchAccount,
            Match: NavLinkMatch.Prefix,
            Description: "Manage multiple compute provider profiles including Google Colab accounts"),
        new(
            Title: "Provisioning",
            Href: "/setup",
            Icon: Icons.Material.Filled.Tune,
            Match: NavLinkMatch.Prefix,
            Description: "Configure server, select provider profile, and provision inference runtimes"),
        new(
            Title: "GPU Instances",
            Href: "/instances",
            Icon: Icons.Material.Filled.Memory,
            Match: NavLinkMatch.Prefix,
            Description: "Monitor provisioned GPU/Colab instances, status, and aggregate health checks"),
        new(
            Title: "Models",
            Href: "/models",
            Icon: Icons.Material.Filled.Storage,
            Match: NavLinkMatch.Prefix,
            Description: "Server-owned GGUF model discovery, configuration, and downloads"),
        new(
            Title: "Self-Hosted AI",
            Href: "/self-hosted",
            Icon: Icons.Material.Filled.Dns,
            Match: NavLinkMatch.Prefix,
            Description: "Connect self-hosted OpenAI-compatible inference servers (llama.cpp, vLLM, LM Studio, Ollama)"),
        new(
            Title: "Inference Chat",
            Href: "/inference-chat",
            Icon: Icons.Material.Filled.Chat,
            Match: NavLinkMatch.Prefix,
            Description: "Send operational test prompts to the configured inference model"),
        new(
            Title: "Workflows",
            Href: "/workflows",
            Icon: Icons.Material.Filled.AccountTree,
            Match: NavLinkMatch.Prefix,
            Description: "Browse, inspect, create, and update Elsa-aligned workflow definitions"),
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
