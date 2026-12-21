namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Numeric parameter constraints supplied by the Server authoring catalog.</summary>
public sealed record WorkflowAuthoringNumericConstraints(double? Minimum, double? Maximum, double? ExclusiveMinimum, double? ExclusiveMaximum, double? MultipleOf);
/// <summary>String parameter constraints supplied by the Server authoring catalog.</summary>
public sealed record WorkflowAuthoringStringConstraints(int? MinLength, int? MaxLength, string? Format, string? Prefix, string? Suffix, string? Regex);
/// <summary>Declarative implementation package metadata supplied with a custom action.</summary>
public sealed record WorkflowAuthoringPackageMetadata(string PackageId, string Version, string DistributionType, string Runtime, string ExecutionTarget, IReadOnlyList<string> SupportedPlatforms, IReadOnlyList<WorkflowAuthoringDependencyMetadata> Dependencies, string Sha256);
/// <summary>Declarative package dependency metadata.</summary>
public sealed record WorkflowAuthoringDependencyMetadata(string Id, string VersionRange, bool Required);
