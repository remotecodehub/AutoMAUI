namespace AutoMAUI.Server.Domain.Inference;

/// <summary>
/// Lifecycle and validation state of a self-hosted inference profile.
/// </summary>
public enum SelfHostedProfileStatus
{
    /// <summary>Profile has been created or modified and has not yet passed validation and single-model discovery.</summary>
    Unvalidated = 0,

    /// <summary>Profile passed connectivity, authentication, and single-model discovery validation.</summary>
    Valid = 1,

    /// <summary>Profile is currently connected as the active dynamic inference provider.</summary>
    Connected = 2,

    /// <summary>The configured endpoint could not be reached.</summary>
    Unreachable = 3,

    /// <summary>The endpoint rejected the configured API key (HTTP 401/403).</summary>
    AuthFailed = 4,

    /// <summary>Model discovery failed because zero or multiple models were returned.</summary>
    ModelDiscoveryFailed = 5
}
