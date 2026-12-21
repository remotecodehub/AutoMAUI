using AutoMAUI.Server.Application.Workflows.Authoring;

namespace AutoMAUI.Server.Workflows;

/// <summary>
/// HTTP response DTO returning the live workflow authoring catalog built dynamically from
/// built-in Elsa activities and registered active custom action manifests.
/// </summary>
/// <param name="GeneratedAtUtc">UTC timestamp when the catalog snapshot was assembled.</param>
/// <param name="OwnerScope">Ownership/tenant scope used for custom manifest discovery.</param>
/// <param name="BuiltInActivities">Supported built-in Elsa activities.</param>
/// <param name="CustomActions">Registered, active, non-deprecated custom actions.</param>
public sealed record WorkflowAuthoringCatalogResponse(
    DateTimeOffset GeneratedAtUtc,
    string OwnerScope,
    IReadOnlyList<WorkflowAuthoringActionMetadata> BuiltInActivities,
    IReadOnlyList<WorkflowAuthoringActionMetadata> CustomActions,
    string ServerVersion = "unknown");
