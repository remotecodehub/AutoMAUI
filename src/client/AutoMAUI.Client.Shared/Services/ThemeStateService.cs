namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Default scoped implementation of <see cref="IThemeStateService"/>.
/// </summary>
/// <param name="initialDarkMode">The initial dark mode value.</param>
public sealed class ThemeStateService(bool initialDarkMode = false) : IThemeStateService
{
    /// <summary>
    /// Backing field for <see cref="IsDarkMode"/>.
    /// </summary>
    private bool _isDarkMode = initialDarkMode;

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public bool IsDarkMode => _isDarkMode;

    /// <inheritdoc />
    public void SetDarkMode(bool isDarkMode)
    {
        if (_isDarkMode == isDarkMode)
        {
            return;
        }

        _isDarkMode = isDarkMode;
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void ToggleDarkMode() => SetDarkMode(!_isDarkMode);
}
