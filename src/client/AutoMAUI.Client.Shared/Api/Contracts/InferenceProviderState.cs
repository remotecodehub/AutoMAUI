namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// Represents the deterministic lifecycle state of the configured inference provider reported by AutoMAUI Server.
/// </summary>
public enum InferenceProviderState
{
    /// <summary>
    /// The provider is configured and idle; no model loading or endpoint initialization has been requested.
    /// </summary>
    Stopped = 0,

    /// <summary>
    /// The provider is initiating connection or runtime startup.
    /// </summary>
    Starting = 1,

    /// <summary>
    /// The provider is loading or preparing the configured model.
    /// </summary>
    LoadingModel = 2,

    /// <summary>
    /// The provider is initialized and ready to serve generation requests.
    /// </summary>
    Ready = 3,

    /// <summary>
    /// Inference is disabled or the configured provider endpoint is currently unreachable.
    /// </summary>
    Unavailable = 4,

    /// <summary>
    /// Provider initialization, warm-up, or runtime verification failed.
    /// </summary>
    Failed = 5
}
