namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Represents the startup/restoration authentication state of the interactive client session.
/// </summary>
public enum AuthInitializationState
{
    /// <summary>Session initialization has not yet run.</summary>
    NotInitialized = 0,

    /// <summary>An interactive JWT Bearer session was restored and validated against the Server.</summary>
    Authenticated = 1,

    /// <summary>No interactive JWT session was found in storage (scoped API keys are not interactive sessions).</summary>
    MissingSession = 2,

    /// <summary>A restored JWT session had already expired locally or on the Server.</summary>
    ExpiredSession = 3,

    /// <summary>A restored JWT session was rejected by the Server (HTTP 401 or invalid token).</summary>
    RejectedSession = 4,

    /// <summary>The Server could not be reached due to a network or timeout error; existing credentials were preserved.</summary>
    ServerUnavailable = 5,

    /// <summary>The Server authentication validation endpoint (<c>/api/v1/auth/me</c>) was temporarily unavailable.</summary>
    AuthEndpointUnavailable = 6
}
