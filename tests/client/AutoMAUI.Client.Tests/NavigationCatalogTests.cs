using AutoMAUI.Client.Shared.Services;
using Microsoft.AspNetCore.Components.Routing;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies navigation metadata exposed by <see cref="NavigationCatalog"/>.
/// </summary>
public sealed class NavigationCatalogTests
{
    /// <summary>
    /// Verifies that the catalog exposes all implemented Stage 04 routes with valid metadata.
    /// </summary>
    [Fact]
    public void PrimaryItems_ContainsOnlyImplementedRoutes()
    {
        var catalog = new NavigationCatalog();

        Assert.Equal(13, catalog.PrimaryItems.Count);
        Assert.Equal(
            [
                "/", "/setup-status", "/account", "/api-keys", "/provider-profiles",
                "/setup", "/instances", "/models", "/self-hosted", "/inference-chat", "/workflows",
                "/server-status", "/about"
            ],
            catalog.PrimaryItems.Select(static i => i.Href).ToArray());
        Assert.Equal(NavLinkMatch.All, catalog.PrimaryItems[0].Match);
        Assert.All(catalog.PrimaryItems, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Icon));
        });
    }
}
