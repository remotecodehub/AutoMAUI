namespace AutoMAUI.Client.Shared.Services;

/// <summary>
/// Represents the observed connectivity status between the client and the AutoMAUI Server.
/// </summary>
public enum ServerConnectivityState
{
    /// <summary>
    /// No connectivity check has been executed yet.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// A connectivity check is currently in progress.
    /// </summary>
    Checking = 1,

    /// <summary>
    /// Both liveness and readiness health probes reported a healthy server.
    /// </summary>
    Connected = 2,

    /// <summary>
    /// The server responded to liveness, but readiness is degraded or not yet ready.
    /// </summary>
    Degraded = 3,

    /// <summary>
    /// The server could not be reached or refused the connection.
    /// </summary>
    Unavailable = 4,

    /// <summary>
    /// The connectivity check timed out before receiving a response.
    /// </summary>
    Timeout = 5,

    /// <summary>
    /// No valid AutoMAUI Server base address is configured.
    /// </summary>
    NotConfigured = 6,

    /// <summary>
    /// The connectivity check failed due to an unexpected HTTP or payload error.
    /// </summary>
    Error = 7
}
