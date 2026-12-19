namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Identifies the runtime host executing the shared AutoMAUI client application logic.
/// </summary>
public enum ClientHostKind
{
    /// <summary>Native .NET MAUI desktop application (Windows or macOS/Mac Catalyst).</summary>
    MauiDesktop = 0,

    /// <summary>Native .NET MAUI mobile application (Android or iOS).</summary>
    MauiMobile = 1,

    /// <summary>Standalone Blazor WebAssembly browser application.</summary>
    WebAssembly = 2,

    /// <summary>Standalone .NET console CLI host.</summary>
    Cli = 3
}
