namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Provides host-specific device form factor and platform descriptions to the shared UI.
/// </summary>
public interface IFormFactor
{
    /// <summary>
    /// Gets the current device form factor (for example, <c>Desktop</c>, <c>Phone</c>, or <c>Web</c>).
    /// </summary>
    /// <returns>A human-readable form factor description.</returns>
    string GetFormFactor();

    /// <summary>
    /// Gets the current host operating system or runtime platform description.
    /// </summary>
    /// <returns>A human-readable platform description.</returns>
    string GetPlatform();
}
