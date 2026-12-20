namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Identifies why the global interactive login dialog was requested.
/// </summary>
public enum AuthPromptReason
{
    /// <summary>Application startup completed without a valid interactive session on a protected route.</summary>
    StartupUnauthenticated = 0,

    /// <summary>User navigated to a protected route without an active interactive session.</summary>
    ProtectedRoute = 1,

    /// <summary>Previously restored interactive session expired or was rejected during startup validation.</summary>
    SessionExpired = 2,

    /// <summary>A protected Server API request returned HTTP 401 Unauthorized.</summary>
    UnauthorizedResponse = 3,

    /// <summary>User explicitly initiated sign-in from the application shell.</summary>
    ManualSignIn = 4
}
