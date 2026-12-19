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
    /// Verifies that the catalog exposes only implemented routes with valid metadata.
    /// </summary>
    [Fact]
    public void PrimaryItems_ContainsOnlyImplementedRoutes()
    {
        var catalog = new NavigationCatalog();

        Assert.Equal(4, catalog.PrimaryItems.Count);
        Assert.Collection(
            catalog.PrimaryItems,
            overview =>
            {
                Assert.Equal("Overview", overview.Title);
                Assert.Equal("/", overview.Href);
                Assert.Equal(NavLinkMatch.All, overview.Match);
                Assert.False(string.IsNullOrWhiteSpace(overview.Icon));
            },
            workflows =>
            {
                Assert.Equal("Workflows", workflows.Title);
                Assert.Equal("/workflows", workflows.Href);
                Assert.Equal(NavLinkMatch.Prefix, workflows.Match);
                Assert.False(string.IsNullOrWhiteSpace(workflows.Icon));
            },
            serverStatus =>
            {
                Assert.Equal("Server Status", serverStatus.Title);
                Assert.Equal("/server-status", serverStatus.Href);
                Assert.Equal(NavLinkMatch.Prefix, serverStatus.Match);
                Assert.False(string.IsNullOrWhiteSpace(serverStatus.Icon));
            },
            about =>
            {
                Assert.Equal("About", about.Title);
                Assert.Equal("/about", about.Href);
                Assert.Equal(NavLinkMatch.Prefix, about.Match);
                Assert.False(string.IsNullOrWhiteSpace(about.Icon));
            });
    }
}
