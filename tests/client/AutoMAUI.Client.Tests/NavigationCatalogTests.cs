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

        Assert.Equal(7, catalog.PrimaryItems.Count);
        Assert.Equal(
            ["/", "/workflows", "/setup", "/instances", "/inference-chat", "/server-status", "/about"],
            catalog.PrimaryItems.Select(static i => i.Href).ToArray());
        Assert.Equal(NavLinkMatch.All, catalog.PrimaryItems[0].Match);
        Assert.All(catalog.PrimaryItems, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Icon));
        });
    }
}
