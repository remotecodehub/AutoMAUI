namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Provides the ordered set of navigation items exposed by the shared client shell.
/// </summary>
public interface INavigationCatalog
{
    /// <summary>
    /// Gets the primary navigation items for the current application stage.
    /// </summary>
    IReadOnlyList<NavigationItem> PrimaryItems { get; }
}
