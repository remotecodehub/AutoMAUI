namespace AutoMAUI.Server.Application.Models;

/// <summary>
/// Represents the outcome of a model configuration or download operation.
/// </summary>
/// <param name="IsSuccess">Whether the operation succeeded.</param>
/// <param name="IsConflict">Whether the operation was rejected due to an in-progress conflicting download.</param>
/// <param name="Snapshot">The resulting <see cref="ModelStatusSnapshot"/>, when available.</param>
/// <param name="ValidationErrors">Field-level validation errors, when the request was invalid.</param>
/// <param name="ErrorMessage">A safe, secret-free error summary when the operation failed.</param>
public sealed record ModelOperationResult(
    bool IsSuccess,
    bool IsConflict,
    ModelStatusSnapshot? Snapshot,
    IReadOnlyDictionary<string, string[]> ValidationErrors,
    string? ErrorMessage)
{
    /// <summary>
    /// Creates a successful operation result carrying the latest status snapshot.
    /// </summary>
    /// <param name="snapshot">The resulting model status snapshot.</param>
    /// <returns>A successful <see cref="ModelOperationResult"/>.</returns>
    public static ModelOperationResult Success(ModelStatusSnapshot snapshot) =>
        new(true, false, snapshot, new Dictionary<string, string[]>(), null);

    /// <summary>
    /// Creates a validation-failure operation result.
    /// </summary>
    /// <param name="errors">The field-level validation errors.</param>
    /// <param name="message">An optional safe summary message.</param>
    /// <returns>A failed <see cref="ModelOperationResult"/>.</returns>
    public static ModelOperationResult ValidationFailure(
        IReadOnlyDictionary<string, string[]> errors,
        string? message = null) =>
        new(false, false, null, errors, message ?? "Model configuration validation failed.");

    /// <summary>
    /// Creates a conflict operation result indicating another download is already active.
    /// </summary>
    /// <param name="snapshot">The current active download snapshot.</param>
    /// <param name="message">A safe conflict message.</param>
    /// <returns>A conflict <see cref="ModelOperationResult"/>.</returns>
    public static ModelOperationResult Conflict(ModelStatusSnapshot snapshot, string message) =>
        new(false, true, snapshot, new Dictionary<string, string[]>(), message);
}
