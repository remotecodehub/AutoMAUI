namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Classifies safe failure categories for structured inference generation operations.
/// </summary>
public enum InferenceErrorKind
{
    /// <summary>
    /// The inference provider is disabled or unreachable.
    /// </summary>
    Unavailable = 0,

    /// <summary>
    /// The generation request violated input or size validation constraints.
    /// </summary>
    Validation = 1,

    /// <summary>
    /// The inference request exceeded its configured timeout.
    /// </summary>
    Timeout = 2,

    /// <summary>
    /// The inference request was canceled by the caller.
    /// </summary>
    Canceled = 3,

    /// <summary>
    /// The provider returned malformed JSON or output that violated required structural constraints.
    /// </summary>
    InvalidResponse = 4,

    /// <summary>
    /// The provider response exceeded configured output size limits.
    /// </summary>
    ResponseTooLarge = 5,

    /// <summary>
    /// The provider encountered an operational error while processing the request.
    /// </summary>
    ProviderFailure = 6
}
