namespace AutoMAUI.Client.Shared.DependencyInjection;

/// <summary>
/// Represents client-side presentation and host metadata options shared across client hosts.
/// </summary>
public sealed class ClientAppOptions
{
    /// <summary>
    /// Gets or sets the user-facing application title.
    /// </summary>
    public string ApplicationName { get; set; } = "AutoMAUI";

    /// <summary>
    /// Gets or sets the concise application subtitle shown in the shell and overview surfaces.
    /// </summary>
    public string ApplicationSubtitle { get; set; } = "AI-assisted workflow automation platform";

    /// <summary>
    /// Gets or sets the logical client host name (for example, <c>MAUI Hybrid</c> or <c>WebAssembly</c>).
    /// </summary>
    public string HostName { get; set; } = "Client";

    /// <summary>
    /// Gets or sets a value indicating whether dark mode is enabled by default before system preference detection.
    /// </summary>
    public bool DefaultDarkMode { get; set; }
}
