using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Classifies the schema evolution status when comparing a baseline structured type version
/// against a candidate (newer or target) structured type version (Issue #10).
/// </summary>
public enum TypeSchemaEvolutionStatus
{
    /// <summary>
    /// Schemas are identical.
    /// </summary>
    Identical,

    /// <summary>
    /// Candidate schema is backward-compatible with the baseline schema
    /// (for example, an optional property was added, a required property was relaxed to optional,
    /// or a property type widened compatibly within the same major version).
    /// </summary>
    Compatible,

    /// <summary>
    /// Candidate schema introduces breaking changes
    /// (for example, type removed, property removed, required property added without default,
    /// incompatible property type or nullability change, or major version bump).
    /// </summary>
    Incompatible,

    /// <summary>
    /// Referenced type or schema version is unknown or malformed.
    /// </summary>
    Unknown
}

/// <summary>
/// Result of evaluating schema evolution between two versions of a structured type (Issue #10).
/// </summary>
public sealed record TypeSchemaEvolutionResult
{
    /// <summary>
    /// Overall schema evolution classification.
    /// </summary>
    public required TypeSchemaEvolutionStatus Status { get; init; }

    /// <summary>
    /// Indicates whether the evolution is compatible (<see cref="TypeSchemaEvolutionStatus.Identical"/> or <see cref="TypeSchemaEvolutionStatus.Compatible"/>).
    /// </summary>
    public bool IsCompatible => Status is TypeSchemaEvolutionStatus.Identical or TypeSchemaEvolutionStatus.Compatible;

    /// <summary>
    /// Diagnostics explaining any breaking or notable changes.
    /// </summary>
    public required IReadOnlyList<PackageDiagnostic> Diagnostics { get; init; }
}

/// <summary>
/// Evaluates deterministic schema evolution rules between structured type definitions (Issue #10).
/// Distinguishes compatible vs incompatible changes, removed types, added/removed properties,
/// property type changes, and property nullability changes without inventing speculative runtime migrations.
/// </summary>
public static class TypeSchemaEvolutionEvaluator
{
    /// <summary>
    /// Evaluates schema evolution from <paramref name="baseline"/> (expected/older schema)
    /// to <paramref name="candidate"/> (actual/newer schema).
    /// If <paramref name="candidate"/> is <c>null</c>, reports <see cref="TypeDiagnosticCodes.TypeRemoved"/>.
    /// </summary>
    public static TypeSchemaEvolutionResult Evaluate(
        StructuredTypeDescriptor? baseline,
        StructuredTypeDescriptor? candidate)
    {
        var diagnostics = new List<PackageDiagnostic>();

        if (baseline == null)
        {
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.UnknownType,
                "Baseline structured type descriptor is missing or unknown.",
                DiagnosticSeverity.Error));
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Unknown,
                Diagnostics = diagnostics
            };
        }

        if (candidate == null)
        {
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.TypeRemoved,
                $"Structured type '{baseline.TypeId}' was removed.",
                DiagnosticSeverity.Error,
                baseline.TypeId));
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Incompatible,
                Diagnostics = diagnostics
            };
        }

        // Verify identity matches
        if (!string.Equals(baseline.TypeId, candidate.TypeId, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.IncompatibleCustomType,
                $"Cannot compare schema evolution across different structured types: '{baseline.TypeId}' vs '{candidate.TypeId}'.",
                DiagnosticSeverity.Error,
                candidate.TypeId));
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Incompatible,
                Diagnostics = diagnostics
            };
        }

        // Validate schema version strings
        if (!PackageFormatVersionNumber.TryParse(baseline.SchemaVersion, out var baseVer))
        {
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.UnsupportedTypeVersion,
                $"Baseline structured type '{baseline.TypeId}' has an invalid schema version '{baseline.SchemaVersion}'.",
                DiagnosticSeverity.Error,
                baseline.TypeId));
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Unknown,
                Diagnostics = diagnostics
            };
        }

        if (!PackageFormatVersionNumber.TryParse(candidate.SchemaVersion, out var candVer))
        {
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.UnsupportedTypeVersion,
                $"Candidate structured type '{candidate.TypeId}' has an invalid or unknown schema version '{candidate.SchemaVersion}'.",
                DiagnosticSeverity.Error,
                candidate.TypeId));
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Unknown,
                Diagnostics = diagnostics
            };
        }

        bool hasCompatibleChange = false;
        bool hasIncompatibleChange = false;

        // Major version change or version regression
        if (candVer.Major != baseVer.Major || candVer < baseVer)
        {
            hasIncompatibleChange = true;
            diagnostics.Add(new PackageDiagnostic(
                TypeDiagnosticCodes.UnsupportedTypeVersion,
                $"Structured type '{candidate.TypeId}' schema version changed incompatibly from '{baseVer}' to '{candVer}'.",
                DiagnosticSeverity.Error,
                candidate.TypeId));
        }
        else if (candVer.Minor > baseVer.Minor)
        {
            hasCompatibleChange = true;
        }

        var baseProps = baseline.Properties.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var candProps = candidate.Properties.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

        // 1. Check for removed properties or modified properties
        foreach (var (propName, baseProp) in baseProps)
        {
            if (!candProps.TryGetValue(propName, out var candProp))
            {
                hasIncompatibleChange = true;
                diagnostics.Add(new PackageDiagnostic(
                    TypeDiagnosticCodes.TypePropertyRemoved,
                    $"Property '{propName}' on structured type '{baseline.TypeId}' was removed in version '{candidate.SchemaVersion}'.",
                    DiagnosticSeverity.Error,
                    $"{baseline.TypeId}.{propName}"));
                continue;
            }

            // Check property type & nullability changes
            if (!baseProp.Type.Equals(candProp.Type))
            {
                var baseNonNull = baseProp.Type.WithNullability(false);
                var candNonNull = candProp.Type.WithNullability(false);

                if (baseNonNull.Equals(candNonNull))
                {
                    // Only nullability changed on the property
                    // If a property was non-nullable and became nullable (or vice versa), classify explicitly
                    hasIncompatibleChange = true;
                    diagnostics.Add(new PackageDiagnostic(
                        TypeDiagnosticCodes.TypePropertyNullabilityChanged,
                        $"Property '{propName}' on structured type '{baseline.TypeId}' changed nullability from '{baseProp.Type.ToCanonicalString()}' to '{candProp.Type.ToCanonicalString()}'.",
                        DiagnosticSeverity.Error,
                        $"{baseline.TypeId}.{propName}"));
                }
                else if (AutomationTypeCompatibility.IsAssignable(baseProp.Type, candProp.Type))
                {
                    // Compatible widening (e.g. int -> long)
                    hasCompatibleChange = true;
                }
                else
                {
                    hasIncompatibleChange = true;
                    diagnostics.Add(new PackageDiagnostic(
                        TypeDiagnosticCodes.TypePropertyTypeChanged,
                        $"Property '{propName}' on structured type '{baseline.TypeId}' changed type incompatibly from '{baseProp.Type.ToCanonicalString()}' to '{candProp.Type.ToCanonicalString()}'.",
                        DiagnosticSeverity.Error,
                        $"{baseline.TypeId}.{propName}"));
                }
            }

            // Requiredness change: optional -> required without default is incompatible; required -> optional is compatible
            if (!baseProp.IsRequired && candProp.IsRequired && candProp.DefaultValue == null)
            {
                hasIncompatibleChange = true;
                diagnostics.Add(new PackageDiagnostic(
                    TypeDiagnosticCodes.TypePropertyAddedRequired,
                    $"Optional property '{propName}' on structured type '{baseline.TypeId}' became required without a default value.",
                    DiagnosticSeverity.Error,
                    $"{baseline.TypeId}.{propName}"));
            }
            else if (baseProp.IsRequired && !candProp.IsRequired)
            {
                hasCompatibleChange = true;
            }
        }

        // 2. Check for added properties
        foreach (var (propName, candProp) in candProps)
        {
            if (!baseProps.ContainsKey(propName))
            {
                if (candProp.IsRequired && candProp.DefaultValue == null && !candProp.Type.IsNullable)
                {
                    hasIncompatibleChange = true;
                    diagnostics.Add(new PackageDiagnostic(
                        TypeDiagnosticCodes.TypePropertyAddedRequired,
                        $"Required non-nullable property '{propName}' without a default value was added to structured type '{candidate.TypeId}'.",
                        DiagnosticSeverity.Error,
                        $"{candidate.TypeId}.{propName}"));
                }
                else
                {
                    hasCompatibleChange = true;
                }
            }
        }

        if (hasIncompatibleChange)
        {
            return new TypeSchemaEvolutionResult
            {
                Status = TypeSchemaEvolutionStatus.Incompatible,
                Diagnostics = diagnostics
            };
        }

        return new TypeSchemaEvolutionResult
        {
            Status = hasCompatibleChange ? TypeSchemaEvolutionStatus.Compatible : TypeSchemaEvolutionStatus.Identical,
            Diagnostics = diagnostics
        };
    }
}

