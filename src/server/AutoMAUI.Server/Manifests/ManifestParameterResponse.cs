namespace AutoMAUI.Server.Manifests;

/// <summary>Describes a declared custom action input and its validated value constraints.</summary>
public sealed record ManifestParameterResponse(string Name, string Type, bool Required, string Description, string? DefaultValueJson, IReadOnlyList<string> AllowedValuesJson, bool Sensitive, ManifestNumericConstraintsResponse? NumericConstraints, ManifestStringConstraintsResponse? StringConstraints);
/// <summary>Numeric bounds declared for a custom action input.</summary>
public sealed record ManifestNumericConstraintsResponse(double? Minimum, double? Maximum, double? ExclusiveMinimum, double? ExclusiveMaximum, double? MultipleOf);
/// <summary>String bounds and safe format/pattern declared for a custom action input.</summary>
public sealed record ManifestStringConstraintsResponse(int? MinLength, int? MaxLength, string? Format, string? Prefix, string? Suffix, string? Regex);
/// <summary>Describes a declared custom action output.</summary>
public sealed record ManifestOutputResponse(string Name, string Type, string Description, bool Nullable);
/// <summary>Describes a package dependency declared by a custom action manifest.</summary>
public sealed record ManifestDependencyResponse(string Id, string VersionRange, bool Required);
