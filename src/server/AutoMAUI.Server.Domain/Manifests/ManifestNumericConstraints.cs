namespace AutoMAUI.Server.Domain.Manifests;

/// <summary>
/// Represents structured numeric validation constraints declared on a custom action parameter.
/// </summary>
/// <param name="Minimum">Optional inclusive minimum value.</param>
/// <param name="Maximum">Optional inclusive maximum value.</param>
/// <param name="ExclusiveMinimum">Optional exclusive minimum value.</param>
/// <param name="ExclusiveMaximum">Optional exclusive maximum value.</param>
/// <param name="MultipleOf">Optional positive divisor constraint.</param>
public sealed record ManifestNumericConstraints(
    double? Minimum,
    double? Maximum,
    double? ExclusiveMinimum,
    double? ExclusiveMaximum,
    double? MultipleOf);
