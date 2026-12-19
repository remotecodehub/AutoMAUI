using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client.Tests;

/// <summary>
/// Deterministic offline test double for <see cref="IFormFactor"/>.
/// </summary>
/// <param name="formFactor">The form factor string to return.</param>
/// <param name="platform">The platform string to return.</param>
internal sealed class FakeFormFactor(string formFactor = "Desktop", string platform = "TestOS 1.0") : IFormFactor
{
    /// <inheritdoc />
    public string GetFormFactor() => formFactor;

    /// <inheritdoc />
    public string GetPlatform() => platform;
}
