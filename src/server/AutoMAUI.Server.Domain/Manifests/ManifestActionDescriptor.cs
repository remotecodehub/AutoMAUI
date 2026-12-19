namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Describes a single declarative action exposed by a custom action manifest.
/// </summary>
/// <param name="Id">The stable action identifier.</param>
/// <param name="DisplayName">The human-readable display name.</param>
/// <param name="Description">The action description.</param>
/// <param name="Category">The logical action category.</param>
/// <param name="IntegrationFamily">The declared integration family identifier.</param>
/// <param name="ExecutionTarget">The execution target (server-hosted, client-hosted, externally-hosted).</param>
/// <param name="ImplementationPackageId">The package identifier bound to this action.</param>
/// <param name="ImplementationHandler">The logical handler name inside the bound package.</param>
/// <param name="Inputs">The declared input parameter contracts.</param>
/// <param name="Outputs">The declared output contracts.</param>
/// <param name="Capabilities">The declared security capability identifiers.</param>
/// <param name="Deprecation">Optional deprecation metadata.</param>
/// <param name="DriverFramework">Optional automation driver framework name.</param>
/// <param name="DriverName">Optional automation driver package/name.</param>
/// <param name="AutomationBackend">Optional OS automation backend name.</param>
/// <param name="RequiredPermissions">Optional host permissions required by the driver.</param>
public sealed record ManifestActionDescriptor(
    string Id,
    string DisplayName,
    string Description,
    string Category,
    string IntegrationFamily,
    string ExecutionTarget,
    string ImplementationPackageId,
    string ImplementationHandler,
    IReadOnlyList<ManifestActionParameter> Inputs,
    IReadOnlyList<ManifestActionOutput> Outputs,
    IReadOnlyList<string> Capabilities,
    ManifestDeprecationMetadata? Deprecation,
    string? DriverFramework,
    string? DriverName,
    string? AutomationBackend,
    IReadOnlyList<string> RequiredPermissions);
