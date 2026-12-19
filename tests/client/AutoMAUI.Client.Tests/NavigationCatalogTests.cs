using AutoMAUI.Client.Shared.Services;
using Microsoft.AspNetCore.Components.Routing;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies Stage 01 navigation metadata exposed by <see cref="NavigationCatalog"/>.
/// </summary>
public sealed class NavigationCatalogTests
{
    /// <summary>
    /// Verifies that Stage 01 exposes only implemented foundation routes with valid metadata.
    /// </summary>
    [Fact]
    public void PrimaryItems_ContainsOnlyStage01Routes()
    {
        var catalog = new NavigationCatalog();

        Assert.Equal(2, catalog.PrimaryItems.Count);
        Assert.Collection(
            catalog.PrimaryItems,
            overview =>
            {
                Assert.Equal("Overview", overview.Title);
                Assert.Equal("/", overview.Href);
                Assert.Equal(NavLinkMatch.All, overview.Match);
                Assert.False(string.IsNullOrWhiteSpace(overview.Icon));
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
