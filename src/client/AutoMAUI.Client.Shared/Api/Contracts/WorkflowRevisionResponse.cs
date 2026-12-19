namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP response payload representing an immutable workflow revision snapshot.
/// </summary>
/// <param name="Id">The revision identifier.</param>
/// <param name="WorkflowId">The owning workflow identifier.</param>
/// <param name="RevisionNumber">The 1-based revision number.</param>
/// <param name="Name">The workflow name captured in this revision.</param>
/// <param name="Description">The workflow description captured in this revision.</param>
/// <param name="Steps">The declarative steps captured in this revision.</param>
/// <param name="CreatedAtUtc">The UTC timestamp when the revision was created.</param>
public sealed record WorkflowRevisionResponse(
    Guid Id,
    Guid WorkflowId,
    int RevisionNumber,
    string Name,
    string Description,
    IReadOnlyList<WorkflowStepDto> Steps,
    DateTimeOffset CreatedAtUtc);
