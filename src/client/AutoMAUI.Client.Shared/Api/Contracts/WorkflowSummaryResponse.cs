namespace AutoMAUI.Client.Shared.Api.Contracts;

/// <summary>
/// HTTP response payload summarizing a persisted workflow definition from <c>GET /api/workflows</c>.
/// </summary>
/// <param name="Id">The workflow identifier.</param>
/// <param name="Name">The current workflow name.</param>
/// <param name="Description">The current workflow description.</param>
/// <param name="Status">The current lifecycle status.</param>
/// <param name="CurrentRevisionNumber">The latest revision number.</param>
/// <param name="CreatedAtUtc">The UTC creation timestamp.</param>
/// <param name="UpdatedAtUtc">The UTC last-updated timestamp.</param>
public sealed record WorkflowSummaryResponse(
    Guid Id,
    string Name,
    string Description,
    WorkflowStatus Status,
    int CurrentRevisionNumber,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
