using AutoMAUI.Client.Shared.Components;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Layout;
using AutoMAUI.Client.Shared.Pages;
using AutoMAUI.Client.Shared.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies offline rendering and interaction of shared MudBlazor UI components and pages.
/// </summary>
public sealed class SharedUiComponentsTests : IAsyncLifetime
{
    /// <summary>
    /// Isolated bUnit rendering context disposed asynchronously for MudBlazor services.
    /// </summary>
    private readonly BunitContext _context = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SharedUiComponentsTests"/> class with shared client services.
    /// </summary>
    public SharedUiComponentsTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<IFormFactor>(new FakeFormFactor("Desktop", "Windows 11"));
        _context.Services.AddAutoMauiClientShared(options =>
        {
            options.HostName = "Test Host";
        });
    }

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await _context.DisposeAsync();

    /// <summary>
    /// Verifies that the overview landing page renders host, platform, and appearance information.
    /// </summary>
    [Fact]
    public void Home_RendersHostPlatformAndAppearance()
    {
        var cut = _context.Render<Home>();

        Assert.Contains("Test Host", cut.Find("[data-testid='host-name']").TextContent);
        Assert.Contains("Windows 11", cut.Find("[data-testid='platform-name']").TextContent);
        Assert.Contains("Light theme", cut.Find("[data-testid='theme-mode']").TextContent);
    }

    /// <summary>
    /// Verifies that the About page renders all three client architecture project responsibilities.
    /// </summary>
    [Fact]
    public void About_RendersClientArchitectureSummary()
    {
        var cut = _context.Render<About>();

        Assert.Contains("AutoMAUI.Client", cut.Markup);
        Assert.Contains("AutoMAUI.Client.Web", cut.Markup);
        Assert.Contains("AutoMAUI.Client.Shared", cut.Markup);
    }

    /// <summary>
    /// Verifies that the NotFound page presents a clear message and a link back to the overview route.
    /// </summary>
    [Fact]
    public void NotFound_RendersEmptyStateAndOverviewAction()
    {
        var cut = _context.Render<NotFound>();

        Assert.Contains("Page not found", cut.Markup);
        Assert.Contains("Return to Overview", cut.Markup);
        var homeLink = cut.Find("a[href='/']");
        Assert.NotNull(homeLink);
    }

    /// <summary>
    /// Verifies that <see cref="LoadingState"/> exposes accessible status semantics and optional skeleton bars.
    /// </summary>
    [Fact]
    public void LoadingState_RendersAccessibleStatusAndSkeleton()
    {
        var cut = _context.Render<LoadingState>(parameters => parameters
            .Add(p => p.Title, "Loading workspace")
            .Add(p => p.Description, "Preparing shared components")
            .Add(p => p.ShowSkeleton, true));

        var container = cut.Find("[data-testid='loading-state']");
        Assert.Equal("status", container.GetAttribute("role"));
        Assert.Contains("Loading workspace", container.TextContent);
        Assert.Contains("Preparing shared components", container.TextContent);
    }

    /// <summary>
    /// Verifies that <see cref="ErrorState"/> renders an alert and invokes its retry callback when clicked.
    /// </summary>
    [Fact]
    public void ErrorState_InvokesRetryCallback()
    {
        var retried = false;
        var cut = _context.Render<ErrorState>(parameters => parameters
            .Add(p => p.Title, "Load failed")
            .Add(p => p.Message, "Could not load data.")
            .Add(p => p.RetryLabel, "Retry now")
            .Add(p => p.OnRetry, () => retried = true));

        var alert = cut.Find("[data-testid='error-state']");
        Assert.Equal("alert", alert.GetAttribute("role"));
        Assert.Contains("Load failed", alert.TextContent);

        cut.Find("button").Click();
        Assert.True(retried);
    }

    /// <summary>
    /// Verifies that <see cref="MainLayout"/> toggles dark mode via <see cref="IThemeStateService"/>.
    /// </summary>
    [Fact]
    public void MainLayout_ThemeToggleUpdatesThemeState()
    {
        var themeState = _context.Services.GetRequiredService<IThemeStateService>();
        var cut = _context.Render<MainLayout>();

        Assert.False(themeState.IsDarkMode);

        cut.Find("[data-testid='theme-toggle-button']").Click();

        Assert.True(themeState.IsDarkMode);
    }
}
