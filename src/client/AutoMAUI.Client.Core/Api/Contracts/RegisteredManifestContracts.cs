namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>A paged Server manifest registry response.</summary>
public sealed record RegisteredManifestPage(IReadOnlyList<RegisteredManifestSummary> Items, int TotalCount, int Page, int PageSize);
/// <summary>A registered manifest summary as returned by the Server registry.</summary>
public sealed record RegisteredManifestSummary(string ManifestId, string CurrentVersion, string SchemaVersion, string DisplayName, string Description, string Publisher, string Status, string PackageId, string DistributionType, string ExecutionTarget, int ActionCount, int VersionCount, int ConcurrencyVersion, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
/// <summary>A registered manifest detail and its latest immutable version.</summary>
public sealed record RegisteredManifestDetail(string ManifestId, string OwnerScope, string CurrentVersion, string SchemaVersion, string DisplayName, string Description, string Publisher, string Status, int ConcurrencyVersion, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc, DateTimeOffset? DeactivatedAtUtc, DateTimeOffset? RemovedAtUtc, int VersionCount, RegisteredManifestVersion LatestVersion);
/// <summary>An immutable registered manifest version.</summary>
public sealed record RegisteredManifestVersion(string ManifestId, string Version, string SchemaVersion, string Format, string ValidatedByRootManifestVersion, string DisplayName, string Description, string Publisher, RegisteredManifestPackage Package, IReadOnlyList<RegisteredManifestAction> Actions, DateTimeOffset RegisteredAtUtc, string RegisteredBy, string RawManifestJson, RegisteredManifestCompatibility? Compatibility = null, IReadOnlyList<RegisteredManifestDependency>? Dependencies = null, string? DeprecationMessage = null);
/// <summary>Package metadata preserved by a registered manifest version.</summary>
public sealed record RegisteredManifestPackage(string PackageId, string Version, string DistributionType, string Runtime, string ExecutionTarget, IReadOnlyList<string> SupportedPlatforms, string EntrypointKind, string EntrypointTarget, string? ToolCommand, string Sha256, string? ImplementationLanguage = null, string? RequiredRuntimeVersion = null, string? SourceUrl = null, string? PublisherSignature = null, bool RequiresUserApprovalToInstall = true);
/// <summary>Action summary preserved by a registered manifest version.</summary>
public sealed record RegisteredManifestAction(string Id, string DisplayName, string Description, string Category, string IntegrationFamily, string ExecutionTarget, IReadOnlyList<string> Capabilities, bool IsDeprecated, int InputCount, int OutputCount, IReadOnlyList<RegisteredManifestParameter>? Inputs = null, IReadOnlyList<RegisteredManifestOutput>? Outputs = null, string? DeprecationMessage = null);
/// <summary>A registered action parameter and its declared constraints.</summary>
public sealed record RegisteredManifestParameter(string Name, string Type, bool Required, string Description, string? DefaultValueJson, IReadOnlyList<string> AllowedValuesJson, bool Sensitive, WorkflowAuthoringNumericConstraints? NumericConstraints, WorkflowAuthoringStringConstraints? StringConstraints);
/// <summary>A registered action output.</summary>
public sealed record RegisteredManifestOutput(string Name, string Type, string Description, bool Nullable);
/// <summary>Registered manifest compatibility contract.</summary>
public sealed record RegisteredManifestCompatibility(string MinServerVersion, string? MaxServerVersion, string? RequiredServerApiVersion, IReadOnlyList<string> SupportedPlatforms);
/// <summary>Registered package dependency.</summary>
public sealed record RegisteredManifestDependency(string Id, string VersionRange, bool Required);
/// <summary>Server-reported package and execution availability, kept distinct from local installation.</summary>
public sealed record RegisteredManifestAvailability(string ManifestId, string Version, string LifecycleStatus, string PackageId, string PackageVersion, string DistributionType, string ExecutionTarget, bool IsManifestRegistered, bool IsManifestActive, bool IsPackageInstalledOnHost, bool IsExecutionAdapterAvailable, bool IsAuthorizedForExecution, string AvailabilityNote);
/// <summary>Authoritative Server-side validation outcome for an unregistered manifest payload.</summary>
public sealed record RegisteredManifestValidationResponse(bool IsValid, string? SchemaVersionUsed, string? RootManifestVersionUsed, string SchemaSource, IReadOnlyList<RegisteredManifestValidationDiagnostic> Errors);
/// <summary>Structured Server manifest validation diagnostic.</summary>
public sealed record RegisteredManifestValidationDiagnostic(string Code, string Field, string Message);
