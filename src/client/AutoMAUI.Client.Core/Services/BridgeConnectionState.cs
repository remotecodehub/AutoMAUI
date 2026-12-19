namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Represents the observed connection state between the Blazor WebAssembly UI and the local CLI HTTP bridge.
/// </summary>
public enum BridgeConnectionState
{
    /// <summary>Local CLI bridge is not applicable or not installed on this host.</summary>
    NotInstalled = 0,

    /// <summary>Local CLI bridge is not currently running or no bridge URL is configured.</summary>
    NotRunning = 1,

    /// <summary>Attempting to connect and validate session pairing with the local CLI bridge.</summary>
    Connecting = 2,

    /// <summary>Connected and paired with the local CLI bridge.</summary>
    Connected = 3,

    /// <summary>The local CLI bridge did not respond or is unreachable.</summary>
    Unavailable = 4,

    /// <summary>The local CLI bridge returned an authorization or protocol error.</summary>
    Error = 5
}
