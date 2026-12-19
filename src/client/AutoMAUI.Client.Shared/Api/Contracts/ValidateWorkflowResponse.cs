namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP response payload representing the outcome of <c>POST /api/workflows/validate</c>.
/// </summary>
/// <param name="IsValid">Whether the workflow definition is valid.</param>
/// <param name="Errors">Any validation errors discovered.</param>
public sealed record ValidateWorkflowResponse(
    bool IsValid,
    IReadOnlyList<WorkflowValidationErrorResponse> Errors);
