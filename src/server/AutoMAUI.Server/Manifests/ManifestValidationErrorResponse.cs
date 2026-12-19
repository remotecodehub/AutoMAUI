namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO representing a single machine-readable manifest validation diagnostic.
/// </summary>
/// <param name="Code">The stable error code aligned with <c>manifestValidation.errorCodes</c>.</param>
/// <param name="Field">The JSON path or logical field associated with the diagnostic.</param>
/// <param name="Message">The safe diagnostic message.</param>
public sealed record ManifestValidationErrorResponse(
    string Code,
    string Field,
    string Message);
