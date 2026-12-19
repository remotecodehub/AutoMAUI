namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Manages the active light or dark theme preference for the shared client UI.
/// </summary>
public interface IThemeStateService
{
    /// <summary>
    /// Occurs when <see cref="IsDarkMode"/> changes.
    /// </summary>
    event Action? Changed;

    /// <summary>
    /// Gets a value indicating whether dark mode is currently active.
    /// </summary>
    bool IsDarkMode { get; }

    /// <summary>
    /// Sets the active theme mode.
    /// </summary>
    /// <param name="isDarkMode"><c>true</c> to enable dark mode; <c>false</c> for light mode.</param>
    void SetDarkMode(bool isDarkMode);

    /// <summary>
    /// Toggles between light mode and dark mode.
    /// </summary>
    void ToggleDarkMode();
}
