namespace AutoMAUI.Client.Shared.Api.Errors;

/// <summary>
/// Represents a safe, structured client-side description of an AutoMAUI Server API failure.
/// </summary>
/// <param name="Kind">The normalized error category.</param>
/// <param name="UserMessage">A safe, user-facing error message free of stack traces or sensitive diagnostics.</param>
/// <param name="StatusCode">The optional HTTP status code returned by the server.</param>
/// <param name="ProblemDetails">The optional RFC 9457 Problem Details payload parsed from the response.</param>
/// <param name="ValidationErrors">Structured validation errors keyed by field name when present.</param>
/// <param name="TraceId">The optional server trace identifier for correlation.</param>
public sealed record ApiError(
    ApiErrorKind Kind,
    string UserMessage,
    int? StatusCode = null,
    ApiProblemDetails? ProblemDetails = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null,
    string? TraceId = null)
{
    /// <summary>
    /// Gets a value indicating whether the failure is potentially transient and suitable for a user retry.
    /// </summary>
    public bool IsTransient => Kind is
        ApiErrorKind.NetworkUnavailable or
        ApiErrorKind.ConnectionRefused or
        ApiErrorKind.Timeout or
        ApiErrorKind.ServiceUnavailable or
        ApiErrorKind.ServerError;
}
