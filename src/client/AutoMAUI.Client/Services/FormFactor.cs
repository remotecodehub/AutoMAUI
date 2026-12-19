using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client.Services;

/// <summary>
/// Provides native .NET MAUI device form factor and platform details for <see cref="IFormFactor"/>.
/// </summary>
public sealed class FormFactor : IFormFactor
{
    /// <inheritdoc />
    public string GetFormFactor() => DeviceInfo.Idiom.ToString();

    /// <inheritdoc />
    public string GetPlatform() => $"{DeviceInfo.Platform} {DeviceInfo.VersionString}";
}
