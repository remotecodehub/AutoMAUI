namespace AutoSerialization;

/// <summary>
/// Stable diagnostic error and warning codes for the AutoMAUI platform-independent type system (Issue #10).
/// All codes map directly to <see cref="AutoCore.DiagnosticCodes"/> so diagnostics are unified across package,
/// manifest, script, graph, and type validation.
/// </summary>
public static class TypeDiagnosticCodes
{
    /// <summary>Type identifier is missing, null, or whitespace.</summary>
    public const string MissingTypeIdentifier = AutoCore.DiagnosticCodes.MissingTypeIdentifier;

    /// <summary>Type identifier is malformed, contains CLR assembly qualification, or violates syntax rules.</summary>
    public const string InvalidTypeIdentifier = AutoCore.DiagnosticCodes.InvalidTypeIdentifier;

    /// <summary>Referenced primitive or built-in type identifier is not recognized.</summary>
    public const string UnknownType = AutoCore.DiagnosticCodes.UnknownType;

    /// <summary>Referenced plugin or service-defined structured type is not registered or unavailable.</summary>
    public const string UnknownPluginType = AutoCore.DiagnosticCodes.UnknownPluginType;

    /// <summary>Source type is not assignable or implicitly convertible to target type.</summary>
    public const string IncompatibleType = AutoCore.DiagnosticCodes.IncompatibleType;

    /// <summary>Nullable value or null literal cannot be assigned to a non-nullable target type.</summary>
    public const string IncompatibleNullability = AutoCore.DiagnosticCodes.IncompatibleNullability;

    /// <summary>Collection type or element type is incompatible between source and target.</summary>
    public const string IncompatibleCollectionType = AutoCore.DiagnosticCodes.IncompatibleCollectionType;

    /// <summary>Structured/custom types have incompatible identities, services, or schemas.</summary>
    public const string IncompatibleCustomType = AutoCore.DiagnosticCodes.IncompatibleCustomType;

    /// <summary>Structured type declares an invalid, unsupported, or incompatible schema version.</summary>
    public const string UnsupportedTypeVersion = AutoCore.DiagnosticCodes.UnsupportedTypeVersion;

    /// <summary>Required type or service metadata is missing for validation.</summary>
    public const string MissingTypeMetadata = AutoCore.DiagnosticCodes.MissingTypeMetadata;

    /// <summary>Type descriptor or structured property definition is inconsistent or malformed.</summary>
    public const string InvalidTypeMetadata = AutoCore.DiagnosticCodes.InvalidTypeMetadata;

    /// <summary>Structured type schema evolution check detected an incompatible schema change.</summary>
    public const string IncompatibleTypeSchema = AutoCore.DiagnosticCodes.IncompatibleTypeSchema;

    /// <summary>Structured type was removed in a newer schema version.</summary>
    public const string TypeRemoved = AutoCore.DiagnosticCodes.TypeRemoved;

    /// <summary>A property was removed from a structured type in a newer schema version.</summary>
    public const string TypePropertyRemoved = AutoCore.DiagnosticCodes.TypePropertyRemoved;

    /// <summary>A required property without a default value was added to a structured type.</summary>
    public const string TypePropertyAddedRequired = AutoCore.DiagnosticCodes.TypePropertyAddedRequired;

    /// <summary>A property's type changed incompatibly in a structured type.</summary>
    public const string TypePropertyTypeChanged = AutoCore.DiagnosticCodes.TypePropertyTypeChanged;

    /// <summary>A property's nullability changed incompatibly in a structured type.</summary>
    public const string TypePropertyNullabilityChanged = AutoCore.DiagnosticCodes.TypePropertyNullabilityChanged;

    /// <summary>An edge or port attempts to flow a void type or references an invalid data port.</summary>
    public const string InvalidPortTypeBinding = AutoCore.DiagnosticCodes.InvalidPortTypeBinding;
}

