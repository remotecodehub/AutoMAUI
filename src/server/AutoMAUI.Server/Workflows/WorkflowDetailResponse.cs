using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response payload representing a workflow definition together with its latest revision snapshot.
/// </summary>
/// <param name="Id">The workflow identifier.</param>
/// <param name="Name">The current workflow name.</param>
/// <param name="Description">The current workflow description.</param>
/// <param name="Status">The current lifecycle status.</param>
/// <param name="CurrentRevisionNumber">The latest revision number.</param>
/// <param name="CreatedAtUtc">The UTC creation timestamp.</param>
/// <param name="UpdatedAtUtc">The UTC last-updated timestamp.</param>
/// <param name="LatestRevision">The latest immutable revision snapshot.</param>
public sealed record WorkflowDetailResponse(
    Guid Id,
    string Name,
    string Description,
    WorkflowStatus Status,
    int CurrentRevisionNumber,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    WorkflowRevisionResponse LatestRevision);
