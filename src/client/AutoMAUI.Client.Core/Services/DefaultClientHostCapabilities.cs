namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Default capability profile derived from <see cref="ClientHostKind"/>.
/// </summary>
/// <param name="hostKind">The active client host kind.</param>
public sealed class DefaultClientHostCapabilities(ClientHostKind hostKind) : IClientHostCapabilities
{
    /// <inheritdoc />
    public ClientHostKind HostKind => hostKind;

    /// <inheritdoc />
    public bool SupportsDesktopSetup => hostKind is ClientHostKind.MauiDesktop or ClientHostKind.Cli;

    /// <inheritdoc />
    public bool SupportsSecureSecretStorage => hostKind is ClientHostKind.MauiDesktop or ClientHostKind.MauiMobile or ClientHostKind.Cli;

    /// <inheritdoc />
    public bool SupportsProvisioningManagement => hostKind is ClientHostKind.MauiDesktop or ClientHostKind.Cli;

    /// <inheritdoc />
    public bool SupportsLocalCliBridgeClient => hostKind == ClientHostKind.WebAssembly;
}
