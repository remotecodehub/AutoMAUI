namespace AutoMAUI.Client.Shared.Api.Errors;

/// <summary>
/// Represents the typed outcome of an AutoMAUI Server API call without throwing on expected failures.
/// </summary>
/// <typeparam name="T">The response payload type.</typeparam>
public sealed record ApiResult<T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApiResult{T}"/> class.
    /// </summary>
    /// <param name="isSuccess">Whether the request succeeded.</param>
    /// <param name="value">The deserialized payload when successful.</param>
    /// <param name="error">The structured error when unsuccessful.</param>
    private ApiResult(bool isSuccess, T? value, ApiError? error)
    {
        IsSuccess = isSuccess;
        Value = value;
        Error = error;
    }

    /// <summary>
    /// Gets a value indicating whether the API call succeeded.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Gets the response payload when <see cref="IsSuccess"/> is <see langword="true"/>.
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// Gets the structured failure details when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public ApiError? Error { get; }

    /// <summary>
    /// Creates a successful <see cref="ApiResult{T}"/> carrying <paramref name="value"/>.
    /// </summary>
    /// <param name="value">The deserialized response payload.</param>
    /// <returns>A successful result instance.</returns>
    public static ApiResult<T> Success(T value) => new(true, value, null);

    /// <summary>
    /// Creates a failed <see cref="ApiResult{T}"/> carrying <paramref name="error"/>.
    /// </summary>
    /// <param name="error">The structured API error.</param>
    /// <returns>A failed result instance.</returns>
    public static ApiResult<T> Failure(ApiError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(false, default, error);
    }
}
