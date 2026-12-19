namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Immutable snapshot of the WebAssembly-to-local-CLI bridge connection status.
/// </summary>
/// <param name="State">The current connection state.</param>
/// <param name="BridgeEndpoint">The loopback bridge endpoint URL, if configured.</param>
/// <param name="ForwardedServerEndpoint">The AutoMAUI Server endpoint reported by the bridge, if connected.</param>
/// <param name="StatusMessage">A safe, en-US status summary.</param>
/// <param name="LastCheckedAtUtc">UTC timestamp of the last probe, if any.</param>
public sealed record BridgeStatusSnapshot(
    BridgeConnectionState State,
    string? BridgeEndpoint,
    string? ForwardedServerEndpoint,
    string StatusMessage,
    DateTimeOffset? LastCheckedAtUtc = null);
