using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Common;

/// <summary>
/// Represents the explicit outcome of an application use case.
/// </summary>
/// <typeparam name="T">The payload type returned on success.</typeparam>
public sealed class ApplicationResult<T>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApplicationResult{T}"/> class.
    /// </summary>
    /// <param name="isSuccess">Whether the operation succeeded.</param>
    /// <param name="value">The result value when successful.</param>
    /// <param name="errorKind">The error category when unsuccessful.</param>
    /// <param name="errorMessage">A human-readable error message when unsuccessful.</param>
    /// <param name="validationErrors">Structured validation errors when applicable.</param>
    private ApplicationResult(
        bool isSuccess,
        T? value,
        ApplicationErrorKind? errorKind,
        string? errorMessage,
        IReadOnlyList<WorkflowValidationError> validationErrors)
    {
        IsSuccess = isSuccess;
        Value = value;
        ErrorKind = errorKind;
        ErrorMessage = errorMessage;
        ValidationErrors = validationErrors;
    }

    /// <summary>
    /// Gets a value indicating whether the operation succeeded.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Gets the payload value when <see cref="IsSuccess"/> is <see langword="true"/>.
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// Gets the error category when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public ApplicationErrorKind? ErrorKind { get; }

    /// <summary>
    /// Gets the human-readable failure message when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Gets the list of structured validation errors, if any.
    /// </summary>
    public IReadOnlyList<WorkflowValidationError> ValidationErrors { get; }

    /// <summary>
    /// Creates a successful result wrapping the supplied value.
    /// </summary>
    /// <param name="value">The produced value.</param>
    /// <returns>A successful <see cref="ApplicationResult{T}"/>.</returns>
    public static ApplicationResult<T> Success(T value)
    {
        return new ApplicationResult<T>(true, value, null, null, []);
    }

    /// <summary>
    /// Creates a validation failure result.
    /// </summary>
    /// <param name="message">A summary message for the validation failure.</param>
    /// <param name="errors">The individual validation errors.</param>
    /// <returns>A failed <see cref="ApplicationResult{T}"/>.</returns>
    public static ApplicationResult<T> ValidationFailed(
        string message,
        IReadOnlyList<WorkflowValidationError> errors)
    {
        return new ApplicationResult<T>(false, default, ApplicationErrorKind.Validation, message, errors.ToArray());
    }

    /// <summary>
    /// Creates a not-found failure result.
    /// </summary>
    /// <param name="message">A description of the missing resource.</param>
    /// <returns>A failed <see cref="ApplicationResult{T}"/>.</returns>
    public static ApplicationResult<T> NotFound(string message)
    {
        return new ApplicationResult<T>(false, default, ApplicationErrorKind.NotFound, message, []);
    }

    /// <summary>
    /// Creates a conflict failure result.
    /// </summary>
    /// <param name="message">A description of the state conflict.</param>
    /// <returns>A failed <see cref="ApplicationResult{T}"/>.</returns>
    public static ApplicationResult<T> Conflict(string message)
    {
        return new ApplicationResult<T>(false, default, ApplicationErrorKind.Conflict, message, []);
    }

    /// <summary>
    /// Creates a runtime failure result.
    /// </summary>
    /// <param name="message">A safe description of the runtime failure.</param>
    /// <returns>A failed <see cref="ApplicationResult{T}"/>.</returns>
    public static ApplicationResult<T> RuntimeFailed(string message)
    {
        return new ApplicationResult<T>(false, default, ApplicationErrorKind.RuntimeFailure, message, []);
    }
}
