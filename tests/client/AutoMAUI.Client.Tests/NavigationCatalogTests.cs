using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Layout;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies categorized navigation metadata, route-protection classification, and
/// <see cref="NavMenu"/> MudBlazor <c>MudNavGroup</c> / Root-only visibility behavior.
/// </summary>
public sealed class NavigationCatalogTests
{
    /// <summary>
    /// Verifies that the catalog exposes all implemented standard routes in <see cref="INavigationCatalog.PrimaryItems"/>
    /// with valid metadata and zero duplicates.
    /// </summary>
    [Fact]
    public void PrimaryItems_ContainsAllImplementedStandardRoutesWithoutDuplicates()
    {
        var catalog = new NavigationCatalog();

        Assert.Equal(14, catalog.PrimaryItems.Count);
        Assert.Equal(
            [
                "/", "/setup-status", "/account", "/api-keys", "/provider-profiles",
                "/setup", "/instances", "/models", "/self-hosted", "/inference-chat", "/workflows", "/manifests",
                "/server-status", "/about"
            ],
            catalog.PrimaryItems.Select(static i => i.Href).ToArray());
        Assert.Equal(NavLinkMatch.All, catalog.PrimaryItems[0].Match);
        Assert.All(catalog.PrimaryItems, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title));
            Assert.False(string.IsNullOrWhiteSpace(item.Icon));
            Assert.False(item.RequiresRoot);
        });
    }

    /// <summary>
    /// Verifies that categorized groups cover every route exactly once, include <c>Server Admin</c>
    /// as Root-only inside <c>System</c>, and have non-empty titles and icons.
    /// </summary>
    [Fact]
    public void Groups_CategorizeAllRoutesUniquelyWithRootOnlyAdmin()
    {
        var catalog = new NavigationCatalog();

        Assert.Equal(
            ["Overview", "Account & Security", "Inference & Providers", "Automation", "System"],
            catalog.Groups.Select(static g => g.Title).ToArray());

        var allItems = catalog.Groups.SelectMany(static g => g.Items).ToArray();
        Assert.Equal(15, allItems.Length);
        Assert.Equal(allItems.Length, allItems.Select(static i => i.Href).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var admin = Assert.Single(allItems, static i => i.Href == "/admin");
        Assert.True(admin.RequiresRoot);
        Assert.True(admin.RequiresAuthentication);
        Assert.Contains(admin, catalog.Groups.Single(static g => g.Id == "system").Items);

        var selfHosted = Assert.Single(allItems, static i => i.Href == "/self-hosted");
        Assert.Contains(selfHosted, catalog.Groups.Single(static g => g.Id == "inference-providers").Items);
    }

    /// <summary>
    /// Verifies public vs protected and Root-only route classification.
    /// </summary>
    [Theory]
    [InlineData("/", false, false)]
    [InlineData("/about", false, false)]
    [InlineData("/server-status", false, false)]
    [InlineData("/account", false, false)]
    [InlineData("/setup-status", true, false)]
    [InlineData("/api-keys", true, false)]
    [InlineData("/provider-profiles", true, false)]
    [InlineData("/setup", true, false)]
    [InlineData("/instances", true, false)]
    [InlineData("/models", true, false)]
    [InlineData("/self-hosted", true, false)]
    [InlineData("/inference-chat", true, false)]
    [InlineData("/workflows", true, false)]
    [InlineData("/workflows/123", true, false)]
    [InlineData("/admin", true, true)]
    public void RouteClassification_DistinguishesPublicProtectedAndRootRoutes(
        string path,
        bool expectedProtected,
        bool expectedRootOnly)
    {
        var catalog = new NavigationCatalog();
        Assert.Equal(expectedProtected, catalog.IsProtectedRoute(path));
        Assert.Equal(expectedRootOnly, catalog.IsRootOnlyRoute(path));
    }

    /// <summary>
    /// Verifies that <see cref="NavMenu"/> renders categorized <c>MudNavGroup</c> sections and hides
    /// <c>Server Admin</c> until a user holding the <c>Root</c> role signs in.
    /// </summary>
    [Fact]
    public async Task NavMenu_RendersCategorizedGroupsAndTogglesRootAdminVisibility()
    {
        await using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddMudServices();
        ctx.Services.AddSingleton(new ClientAppOptions());
        ctx.Services.AddSingleton<INavigationCatalog, NavigationCatalog>();

        var session = new AuthSessionService(new InMemorySecretStore(isSupported: false));
        ctx.Services.AddSingleton<IAuthSessionService>(session);

        var cut = ctx.Render<NavMenu>();

        Assert.NotNull(cut.Find("[data-testid='nav-group-overview']"));
        Assert.NotNull(cut.Find("[data-testid='nav-group-account-security']"));
        Assert.NotNull(cut.Find("[data-testid='nav-group-inference-providers']"));
        Assert.NotNull(cut.Find("[data-testid='nav-group-automation']"));
        Assert.NotNull(cut.Find("[data-testid='nav-group-system']"));
        Assert.Empty(cut.FindAll("[data-testid='nav-admin-link']"));

        // Sign in as a non-Root User -> Server Admin stays hidden.
        await session.SetTokenAsync(new AuthTokenResult(
            "jwt-user", "Bearer", DateTimeOffset.UtcNow.AddHours(1), "u1", "user@automaui.local", ["User"], [], false));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid='nav-admin-link']")));

        // Sign in as Root -> Server Admin appears immediately inside System group.
        await session.SetTokenAsync(new AuthTokenResult(
            "jwt-root", "Bearer", DateTimeOffset.UtcNow.AddHours(1), "r1", "root@automaui.local", ["Root"], [], false));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid='nav-admin-link']")));
    }
}
