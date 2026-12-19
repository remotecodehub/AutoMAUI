namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Describes host-specific capabilities so shared UI and workflows adapt without scattering platform checks.
/// </summary>
public interface IClientHostCapabilities
{
    /// <summary>Gets the active client host kind.</summary>
    ClientHostKind HostKind { get; }

    /// <summary>Gets a value indicating whether the host supports desktop initial setup and backend secret administration.</summary>
    bool SupportsDesktopSetup { get; }

    /// <summary>Gets a value indicating whether the host supports OS-backed secure secret storage.</summary>
    bool SupportsSecureSecretStorage { get; }

    /// <summary>Gets a value indicating whether the host can initiate GPU compute provisioning operations.</summary>
    bool SupportsProvisioningManagement { get; }

    /// <summary>Gets a value indicating whether the host consumes the local CLI HTTP bridge (browser WebAssembly).</summary>
    bool SupportsLocalCliBridgeClient { get; }
}
