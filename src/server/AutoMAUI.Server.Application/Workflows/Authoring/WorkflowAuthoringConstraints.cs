namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>Numeric parameter limits exposed to workflow authoring clients.</summary>
public sealed record WorkflowAuthoringNumericConstraints(double? Minimum, double? Maximum, double? ExclusiveMinimum, double? ExclusiveMaximum, double? MultipleOf);
/// <summary>String parameter limits exposed to workflow authoring clients.</summary>
public sealed record WorkflowAuthoringStringConstraints(int? MinLength, int? MaxLength, string? Format, string? Prefix, string? Suffix, string? Regex);
/// <summary>Package and compatibility metadata exposed for a registered manifest action.</summary>
public sealed record WorkflowAuthoringPackageMetadata(string PackageId, string Version, string DistributionType, string Runtime, string ExecutionTarget, IReadOnlyList<string> SupportedPlatforms, IReadOnlyList<WorkflowAuthoringDependencyMetadata> Dependencies, string Sha256);
/// <summary>Dependency metadata exposed for a registered manifest package.</summary>
public sealed record WorkflowAuthoringDependencyMetadata(string Id, string VersionRange, bool Required);
