namespace AutoMAUI.Server.Domain.Workflows;

/// <summary>
/// Represents a single domain validation failure for a workflow definition.
/// </summary>
/// <param name="Code">A machine-readable validation error code.</param>
/// <param name="Field">The field or path associated with the error.</param>
/// <param name="Message">A human-readable description of the validation failure.</param>
public sealed record WorkflowValidationError(string Code, string Field, string Message);
