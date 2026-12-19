using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client.Web.Services;

/// <summary>
/// Provides browser-based form factor and runtime platform details for the WebAssembly host.
/// </summary>
public sealed class FormFactor : IFormFactor
{
    /// <inheritdoc />
    public string GetFormFactor() => "Web";

    /// <inheritdoc />
    public string GetPlatform() => "Browser (WebAssembly)";
}
