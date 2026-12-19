namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Represents the live, dynamically built workflow authoring catalog combining built-in Elsa activities
/// and registered, active, non-deprecated custom action manifests for the current ownership scope.
/// </summary>
/// <param name="GeneratedAtUtc">The UTC timestamp when the catalog snapshot was assembled.</param>
/// <param name="OwnerScope">The ownership/tenant scope used to query registered custom manifests.</param>
/// <param name="BuiltInActivities">Executable built-in Elsa activities supported by the server.</param>
/// <param name="CustomActions">Registered, active, non-deprecated custom actions from the manifest registry.</param>
public sealed record WorkflowAuthoringCatalog(
    DateTimeOffset GeneratedAtUtc,
    string OwnerScope,
    IReadOnlyList<WorkflowAuthoringActionMetadata> BuiltInActivities,
    IReadOnlyList<WorkflowAuthoringActionMetadata> CustomActions);
