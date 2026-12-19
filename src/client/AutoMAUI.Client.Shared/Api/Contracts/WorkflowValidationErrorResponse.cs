namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP response payload describing a single workflow validation error.
/// </summary>
/// <param name="Code">A machine-readable validation error code.</param>
/// <param name="Field">The field path associated with the error.</param>
/// <param name="Message">A human-readable validation message.</param>
public sealed record WorkflowValidationErrorResponse(
    string Code,
    string Field,
    string Message);
