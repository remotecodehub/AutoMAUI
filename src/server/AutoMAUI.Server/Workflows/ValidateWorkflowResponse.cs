namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response payload representing the result of validating a workflow definition.
/// </summary>
/// <param name="IsValid">Whether the workflow definition is valid.</param>
/// <param name="Errors">Any validation errors discovered.</param>
public sealed record ValidateWorkflowResponse(
    bool IsValid,
    IReadOnlyList<WorkflowValidationErrorResponse> Errors);
