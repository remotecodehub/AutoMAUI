namespace AutoSerialization.Secrets;

/// <summary>
/// Status of a runtime secret resolution attempt.
/// </summary>
public enum SecretResolutionStatus
{
    /// <summary>
    /// The secret was successfully resolved.
    /// </summary>
    Success,

    /// <summary>
    /// The secret was not found at the requested path or key.
    /// </summary>
    NotFound,

    /// <summary>
    /// Provider authentication or authorization failed.
    /// </summary>
    AuthenticationFailed,

    /// <summary>
    /// The provider was unreachable, refused connection, or timed out.
    /// </summary>
    ProviderUnavailable,

    /// <summary>
    /// The secret reference was malformed, invalid, or ambiguous.
    /// </summary>
    InvalidReference,

    /// <summary>
    /// Provider configuration is missing or invalid.
    /// </summary>
    ConfigurationInvalid,

    /// <summary>
    /// No matching secret provider is registered.
    /// </summary>
    ProviderNotFound,

    /// <summary>
    /// An unexpected error occurred while querying the provider.
    /// </summary>
    ProviderError
}
