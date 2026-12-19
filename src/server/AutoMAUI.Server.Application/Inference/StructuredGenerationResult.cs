namespace AutoMAUI.Server.Application.Inference;

/// <summary>
/// Represents the validated outcome of a structured JSON generation request.
/// </summary>
public sealed record StructuredGenerationResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StructuredGenerationResult"/> record.
    /// </summary>
    /// <param name="isSuccess">Whether generation and validation succeeded.</param>
    /// <param name="rawJson">The validated JSON object payload when successful.</param>
    /// <param name="modelId">The model identifier reported for the generation.</param>
    /// <param name="errorKind">The failure classification when unsuccessful.</param>
    /// <param name="safeErrorMessage">A sanitized failure message when unsuccessful.</param>
    private StructuredGenerationResult(
        bool isSuccess,
        string? rawJson,
        string? modelId,
        InferenceErrorKind? errorKind,
        string? safeErrorMessage)
    {
        IsSuccess = isSuccess;
        RawJson = rawJson;
        ModelId = modelId;
        ErrorKind = errorKind;
        SafeErrorMessage = safeErrorMessage;
    }

    /// <summary>
    /// Gets a value indicating whether generation succeeded and passed output validation.
    /// </summary>
    public bool IsSuccess { get; }

    /// <summary>
    /// Gets the validated JSON object string when <see cref="IsSuccess"/> is <see langword="true"/>.
    /// </summary>
    public string? RawJson { get; }

    /// <summary>
    /// Gets the model identifier associated with the generation, if available.
    /// </summary>
    public string? ModelId { get; }

    /// <summary>
    /// Gets the failure category when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public InferenceErrorKind? ErrorKind { get; }

    /// <summary>
    /// Gets the sanitized failure message when <see cref="IsSuccess"/> is <see langword="false"/>.
    /// </summary>
    public string? SafeErrorMessage { get; }

    /// <summary>
    /// Creates a successful structured generation result.
    /// </summary>
    /// <param name="rawJson">The validated JSON object string.</param>
    /// <param name="modelId">The model identifier.</param>
    /// <returns>A successful <see cref="StructuredGenerationResult"/>.</returns>
    public static StructuredGenerationResult Success(string rawJson, string? modelId)
    {
        return new StructuredGenerationResult(true, rawJson, modelId, null, null);
    }

    /// <summary>
    /// Creates a failed structured generation result with a safe diagnostic message.
    /// </summary>
    /// <param name="errorKind">The failure classification.</param>
    /// <param name="safeErrorMessage">A sanitized error description.</param>
    /// <returns>A failed <see cref="StructuredGenerationResult"/>.</returns>
    public static StructuredGenerationResult Failure(InferenceErrorKind errorKind, string safeErrorMessage)
    {
        return new StructuredGenerationResult(false, null, null, errorKind, safeErrorMessage);
    }
}
