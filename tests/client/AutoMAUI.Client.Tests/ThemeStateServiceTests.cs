using AutoMAUI.Client.Shared.Services;
using Xunit;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Verifies theme mode transitions and change notifications for <see cref="ThemeStateService"/>.
/// </summary>
public sealed class ThemeStateServiceTests
{
    /// <summary>
    /// Verifies that toggling dark mode updates <see cref="ThemeStateService.IsDarkMode"/> and notifies subscribers.
    /// </summary>
    [Fact]
    public void ToggleDarkMode_FlipsStateAndRaisesChanged()
    {
        var service = new ThemeStateService(initialDarkMode: false);
        var notificationCount = 0;
        service.Changed += () => notificationCount++;

        service.ToggleDarkMode();
        Assert.True(service.IsDarkMode);
        Assert.Equal(1, notificationCount);

        service.ToggleDarkMode();
        Assert.False(service.IsDarkMode);
        Assert.Equal(2, notificationCount);
    }

    /// <summary>
    /// Verifies that setting the same theme mode does not emit redundant notifications.
    /// </summary>
    [Fact]
    public void SetDarkMode_WhenUnchanged_DoesNotRaiseChanged()
    {
        var service = new ThemeStateService(initialDarkMode: true);
        var notificationCount = 0;
        service.Changed += () => notificationCount++;

        service.SetDarkMode(true);

        Assert.True(service.IsDarkMode);
        Assert.Equal(0, notificationCount);
    }
}
