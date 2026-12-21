namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Describes a built-in Elsa activity or registered active custom manifest action available for workflow authoring.
/// </summary>
/// <param name="ActivityType">The stable activity or custom action identifier.</param>
/// <param name="DisplayName">The human-readable display name.</param>
/// <param name="Description">The action description.</param>
/// <param name="Source">The origin of this action (<c>BuiltIn</c> or <c>CustomManifest</c>).</param>
/// <param name="ManifestId">The owning custom manifest identifier when <paramref name="Source"/> is <c>CustomManifest</c>.</param>
/// <param name="ManifestVersion">The exact SemVer 2.0.0 manifest version when <paramref name="Source"/> is <c>CustomManifest</c>.</param>
/// <param name="IntegrationFamily">The integration family identifier, if applicable.</param>
/// <param name="ExecutionTarget">The declared execution target.</param>
/// <param name="IsExecutableOnServer">Whether this action currently has an authorized executable Elsa implementation on the Server.</param>
/// <param name="Inputs">Declared input parameter metadata.</param>
/// <param name="Outputs">Declared output metadata.</param>
/// <param name="Capabilities">Declared capability identifiers.</param>
public sealed record WorkflowAuthoringActionMetadata(
    string ActivityType,
    string DisplayName,
    string Description,
    string Source,
    string? ManifestId,
    string? ManifestVersion,
    string? IntegrationFamily,
    string ExecutionTarget,
    bool IsExecutableOnServer,
    IReadOnlyList<WorkflowAuthoringParameterMetadata> Inputs,
    IReadOnlyList<WorkflowAuthoringOutputMetadata> Outputs,
    IReadOnlyList<string> Capabilities,
    string? Category = null,
    bool IsDeprecated = false,
    WorkflowAuthoringPackageMetadata? Package = null,
    string? MinimumServerVersion = null,
    string? MaximumServerVersion = null,
    string? RequiredServerApiVersion = null,
    IReadOnlyList<string>? CompatiblePlatforms = null);
