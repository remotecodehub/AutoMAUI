namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Client-side abstraction for detecting and connecting to a user-launched local <c>AutoMAUI.Client.Cli --bridge</c> session.
/// </summary>
public interface IBridgeClient
{
    /// <summary>Occurs when <see cref="CurrentSnapshot"/> changes.</summary>
    event Action? Changed;

    /// <summary>Gets the latest local bridge status snapshot.</summary>
    BridgeStatusSnapshot CurrentSnapshot { get; }

    /// <summary>
    /// Configures the local loopback bridge endpoint and pairing token (kept in memory only) and probes connectivity.
    /// </summary>
    /// <param name="bridgeEndpoint">The loopback HTTP URL printed by <c>AutoMAUI.Client.Cli --bridge</c>.</param>
    /// <param name="sessionToken">The pairing token printed by the local CLI bridge.</param>
    /// <param name="cancellationToken">A token that cancels the probe.</param>
    /// <returns>The resulting <see cref="BridgeStatusSnapshot"/>.</returns>
    Task<BridgeStatusSnapshot> ConnectAsync(
        string bridgeEndpoint,
        string sessionToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Disconnects the current in-memory bridge session without affecting non-bridge browser functionality.
    /// </summary>
    void Disconnect();
}
