using Microsoft.AspNetCore.Components.Routing;

namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Describes a navigation entry rendered by the shared application shell.
/// </summary>
/// <param name="Title">The display label shown in the navigation menu.</param>
/// <param name="Href">The relative application route.</param>
/// <param name="Icon">The MudBlazor Material icon string.</param>
/// <param name="Match">The route matching strategy used to highlight the active item.</param>
/// <param name="Description">A concise accessible description of the destination.</param>
/// <param name="RequiresAuthentication">Whether accessing this route requires an authenticated interactive session.</param>
/// <param name="RequiresRoot">Whether this entry is visible only to users holding the <c>Root</c> role.</param>
/// <param name="TestId">Optional <c>data-testid</c> attribute for deterministic UI tests.</param>
public sealed record NavigationItem(
    string Title,
    string Href,
    string Icon,
    NavLinkMatch Match = NavLinkMatch.Prefix,
    string? Description = null,
    bool RequiresAuthentication = true,
    bool RequiresRoot = false,
    string? TestId = null);
