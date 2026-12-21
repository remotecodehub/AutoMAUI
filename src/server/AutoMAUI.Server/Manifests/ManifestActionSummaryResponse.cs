namespace AutoMAUI.Server.Manifests;

/// <summary>
/// HTTP response DTO summarizing a single action declared inside a registered custom manifest.
/// </summary>
/// <param name="Id">The stable action identifier.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Description">The action description.</param>
/// <param name="Category">The action category.</param>
/// <param name="IntegrationFamily">The integration family identifier.</param>
/// <param name="ExecutionTarget">The declared execution target.</param>
/// <param name="Capabilities">The declared capability identifiers.</param>
/// <param name="IsDeprecated">Whether the action is marked deprecated.</param>
/// <param name="InputCount">The number of declared input parameters.</param>
/// <param name="OutputCount">The number of declared outputs.</param>
public sealed record ManifestActionSummaryResponse(
    string Id,
    string DisplayName,
    string Description,
    string Category,
    string IntegrationFamily,
    string ExecutionTarget,
    IReadOnlyList<string> Capabilities,
    bool IsDeprecated,
    int InputCount,
    int OutputCount,
    IReadOnlyList<ManifestParameterResponse>? Inputs = null,
    IReadOnlyList<ManifestOutputResponse>? Outputs = null,
    string? DeprecationMessage = null);
