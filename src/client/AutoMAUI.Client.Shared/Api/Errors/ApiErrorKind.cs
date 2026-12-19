namespace AutoMAUI.Client.Shared.Api.Errors;

/// <summary>
/// Categorizes client-side and HTTP failures returned by AutoMAUI Server API operations.
/// </summary>
public enum ApiErrorKind
{
    /// <summary>
    /// The server API base address is missing or invalid.
    /// </summary>
    ConfigurationInvalid = 0,

    /// <summary>
    /// The network is unavailable or the host could not be reached.
    /// </summary>
    NetworkUnavailable = 1,

    /// <summary>
    /// The server actively refused the connection.
    /// </summary>
    ConnectionRefused = 2,

    /// <summary>
    /// The request exceeded its configured timeout.
    /// </summary>
    Timeout = 3,

    /// <summary>
    /// The request was canceled by the caller.
    /// </summary>
    Canceled = 4,

    /// <summary>
    /// The server rejected the request due to validation errors (HTTP 400).
    /// </summary>
    Validation = 5,

    /// <summary>
    /// Authentication is required or invalid (HTTP 401).
    /// </summary>
    Unauthorized = 6,

    /// <summary>
    /// The caller is not permitted to perform the requested operation (HTTP 403).
    /// </summary>
    Forbidden = 7,

    /// <summary>
    /// The requested resource was not found (HTTP 404).
    /// </summary>
    NotFound = 8,

    /// <summary>
    /// The operation conflicted with the current server state (HTTP 409).
    /// </summary>
    Conflict = 9,

    /// <summary>
    /// The server or an underlying dependency is temporarily unavailable (HTTP 503).
    /// </summary>
    ServiceUnavailable = 10,

    /// <summary>
    /// The server encountered an internal error (HTTP 5xx).
    /// </summary>
    ServerError = 11,

    /// <summary>
    /// The server returned a malformed or unexpected response payload.
    /// </summary>
    InvalidResponse = 12,

    /// <summary>
    /// An unclassified HTTP or client failure occurred.
    /// </summary>
    Unexpected = 13
}
