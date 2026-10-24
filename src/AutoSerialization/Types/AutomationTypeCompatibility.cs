namespace AutoSerialization;

/// <summary>
/// Authoritative, deterministic rules for type assignability, nullability compatibility,
/// collection covariance, structured type compatibility, and conversion classification (Issue #10).
/// </summary>
/// <remarks>
/// <para>
/// This class evaluates type metadata purely declaratively. It never executes conversions,
/// instantiates objects, loads assemblies, or invokes reflection.
/// </para>
/// <para>
/// Assignable conversions (<c>IsAssignable == true</c>):
/// <list type="bullet">
///   <item><b>Exact identity:</b> <c>T -&gt; T</c> and <c>T? -&gt; T?</c></item>
///   <item><b>Nullable widening:</b> <c>T -&gt; T?</c> for any non-void type <c>T</c></item>
///   <item><b>Null assignment:</b> <c>null -&gt; T?</c> for any nullable target type <c>T?</c> (rejected for non-nullable <c>T</c>)</item>
///   <item><b>Numeric widening:</b> <c>int -&gt; long</c>, <c>int -&gt; double</c>, <c>long -&gt; double</c> (including <c>T -&gt; U?</c> and <c>T? -&gt; U?</c>)</item>
///   <item><b>Universal top type (<c>object</c>):</b> any non-nullable non-void type <c>T -&gt; object</c> or <c>object?</c>; any nullable type <c>T? -&gt; object?</c> (note: <c>T? -&gt; object</c> is rejected because target is non-nullable)</item>
///   <item><b>Collection compatibility:</b> <c>E1[] -&gt; E2[]</c> when collection nullability is compatible AND element type <c>E1</c> is assignable to <c>E2</c> via identity, nullable widening, or reference upcast to <c>object</c>/<c>object?</c> (e.g. <c>string[] -&gt; object[]</c> is assignable; <c>int[] -&gt; double[]</c> is not assignable without element conversion)</item>
///   <item><b>Structured type compatibility:</b> same canonical <c>TypeId</c> (<c>service/&lt;id&gt;/&lt;type&gt;</c>), compatible nullability, and compatible schema version (same major version, target minor &gt;= source minor or unspecified)</item>
/// </list>
/// </para>
/// </remarks>
public static class AutomationTypeCompatibility
{
    /// <summary>
    /// Determines whether a value of <paramref name="sourceType"/> can be assigned directly to <paramref name="targetType"/>.
    /// </summary>
    public static bool IsAssignable(AutomationTypeDescriptor sourceType, AutomationTypeDescriptor targetType) =>
        Evaluate(sourceType, targetType).IsAssignable;

    /// <summary>
    /// Classifies the conversion from <paramref name="sourceType"/> to <paramref name="targetType"/>
    /// as <see cref="TypeConversionKind.Identity"/>, <see cref="TypeConversionKind.Implicit"/>,
    /// <see cref="TypeConversionKind.Explicit"/>, or <see cref="TypeConversionKind.Unsupported"/>.
    /// </summary>
    public static TypeConversionKind ClassifyConversion(AutomationTypeDescriptor sourceType, AutomationTypeDescriptor targetType) =>
        Evaluate(sourceType, targetType).ConversionKind;

    /// <summary>
    /// Evaluates full compatibility and conversion classification between <paramref name="sourceType"/> and <paramref name="targetType"/>,
    /// returning a structured <see cref="TypeCompatibilityResult"/> with deterministic diagnostic codes when incompatible.
    /// </summary>
    public static TypeCompatibilityResult Evaluate(
        AutomationTypeDescriptor sourceType,
        AutomationTypeDescriptor targetType)
    {
        ArgumentNullException.ThrowIfNull(sourceType);
        ArgumentNullException.ThrowIfNull(targetType);

        // 1. Unknown types are never assignable
        if (sourceType.Kind == AutomationTypeKind.Unknown)
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.UnknownType,
                $"Source type '{sourceType.ToCanonicalString()}' is unknown.");
        }

        if (targetType.Kind == AutomationTypeKind.Unknown)
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.UnknownType,
                $"Target type '{targetType.ToCanonicalString()}' is unknown.");
        }

        // 2. Void type rules: void cannot be assigned to or from any value port
        if (sourceType.Kind == AutomationTypeKind.Void || targetType.Kind == AutomationTypeKind.Void)
        {
            if (sourceType.Kind == AutomationTypeKind.Void && targetType.Kind == AutomationTypeKind.Void)
            {
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Identity,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = "Both source and target are 'void'."
                };
            }

            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.InvalidPortTypeBinding,
                $"Cannot assign between '{sourceType.ToCanonicalString()}' and '{targetType.ToCanonicalString()}' because 'void' represents the absence of a value.");
        }

        // 3. Literal 'null' source rules
        if (sourceType.Kind == AutomationTypeKind.Null)
        {
            if (targetType.Kind == AutomationTypeKind.Null)
            {
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Identity,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = "Both source and target are 'null'."
                };
            }

            if (targetType.IsNullable)
            {
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Implicit,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = $"Literal 'null' is implicitly assignable to nullable type '{targetType.ToCanonicalString()}'."
                };
            }

            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.IncompatibleNullability,
                $"Cannot assign 'null' to non-nullable type '{targetType.ToCanonicalString()}'.");
        }

        // Target cannot be the literal 'null' type unless source is 'null'
        if (targetType.Kind == AutomationTypeKind.Null)
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.IncompatibleType,
                $"Cannot assign type '{sourceType.ToCanonicalString()}' to literal 'null' target.");
        }

        // 4. Exact identity check (including nullability and schema version)
        if (sourceType.Equals(targetType))
        {
            return new TypeCompatibilityResult
            {
                IsAssignable = true,
                ConversionKind = TypeConversionKind.Identity,
                SourceType = sourceType,
                TargetType = targetType,
                Message = $"Type '{sourceType.ToCanonicalString()}' is identical to target type."
            };
        }

        // 5. Check underlying base compatibility (ignoring top-level nullability first)
        bool nullabilityCompatible = !sourceType.IsNullable || targetType.IsNullable;

        // 5a. Same underlying type, differing only in nullability (T -> T? vs T? -> T)
        var sourceNonNull = sourceType.WithNullability(false);
        var targetNonNull = targetType.WithNullability(false);

        if (sourceNonNull.Equals(targetNonNull))
        {
            if (nullabilityCompatible)
            {
                // T -> T? (nullable widening)
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Implicit,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = $"Non-nullable '{sourceType.ToCanonicalString()}' widens implicitly to nullable '{targetType.ToCanonicalString()}'."
                };
            }
            else
            {
                // T? -> T (nullable narrowing requires explicit unwrap/check, not implicitly assignable)
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Explicit,
                    TypeDiagnosticCodes.IncompatibleNullability,
                    $"Cannot implicitly assign nullable type '{sourceType.ToCanonicalString()}' to non-nullable type '{targetType.ToCanonicalString()}'.");
            }
        }

        // 5b. Target is universal top type 'object' or 'object?'
        if (targetType.Kind == AutomationTypeKind.Primitive &&
            string.Equals(targetType.TypeId, AutomationTypeIdentifiers.Object, StringComparison.OrdinalIgnoreCase))
        {
            if (nullabilityCompatible)
            {
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Implicit,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = $"Type '{sourceType.ToCanonicalString()}' is implicitly assignable to '{targetType.ToCanonicalString()}'."
                };
            }
            else
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Explicit,
                    TypeDiagnosticCodes.IncompatibleNullability,
                    $"Cannot implicitly assign nullable type '{sourceType.ToCanonicalString()}' to non-nullable '{targetType.ToCanonicalString()}'.");
            }
        }

        // 5c. Source is 'object' or 'object?' and target is a specific type -> Explicit downcast/conversion
        if (sourceType.Kind == AutomationTypeKind.Primitive &&
            string.Equals(sourceType.TypeId, AutomationTypeIdentifiers.Object, StringComparison.OrdinalIgnoreCase))
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Explicit,
                TypeDiagnosticCodes.IncompatibleType,
                $"Cannot implicitly convert '{sourceType.ToCanonicalString()}' to '{targetType.ToCanonicalString()}'; an explicit conversion is required.");
        }

        // 6. Collections compatibility
        if (sourceType.Kind == AutomationTypeKind.Collection || targetType.Kind == AutomationTypeKind.Collection)
        {
            if (sourceType.Kind != AutomationTypeKind.Collection || targetType.Kind != AutomationTypeKind.Collection)
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Unsupported,
                    TypeDiagnosticCodes.IncompatibleCollectionType,
                    $"Cannot assign between collection and non-collection types: '{sourceType.ToCanonicalString()}' -> '{targetType.ToCanonicalString()}'.");
            }

            return EvaluateCollectionCompatibility(sourceType, targetType, nullabilityCompatible);
        }

        // 7. Structured types compatibility
        if (sourceType.Kind == AutomationTypeKind.Structured || targetType.Kind == AutomationTypeKind.Structured)
        {
            if (sourceType.Kind == AutomationTypeKind.Structured &&
                targetType.Kind == AutomationTypeKind.Primitive &&
                string.Equals(targetType.TypeId, AutomationTypeIdentifiers.String, StringComparison.OrdinalIgnoreCase))
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Explicit,
                    TypeDiagnosticCodes.IncompatibleCustomType,
                    $"Cannot implicitly convert structured type '{sourceType.ToCanonicalString()}' to 'string'; an explicit conversion is required.");
            }

            if (sourceType.Kind != AutomationTypeKind.Structured || targetType.Kind != AutomationTypeKind.Structured)
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Unsupported,
                    TypeDiagnosticCodes.IncompatibleCustomType,
                    $"Structured type '{sourceType.ToCanonicalString()}' is not assignable to '{targetType.ToCanonicalString()}'.");
            }

            return EvaluateStructuredCompatibility(sourceType, targetType, nullabilityCompatible);
        }

        // 8. Primitive conversions (numeric widening, explicit conversions, unsupported conversions)
        return EvaluatePrimitiveCompatibility(sourceType, targetType, nullabilityCompatible);
    }

    private static TypeCompatibilityResult EvaluateCollectionCompatibility(
        AutomationTypeDescriptor sourceCollection,
        AutomationTypeDescriptor targetCollection,
        bool collectionNullabilityCompatible)
    {
        var sourceElem = sourceCollection.ElementType!;
        var targetElem = targetCollection.ElementType!;

        // Check element compatibility
        var elemEval = Evaluate(sourceElem, targetElem);

        // In our type system, collection covariance is allowed when:
        // - elements are identical (e.g. string[] -> string[])
        // - elements widen nullability (e.g. string[] -> string?[])
        // - reference/custom/collection elements upcast to object/object? (e.g. string[] -> object[])
        // Numeric widening of elements (e.g. int[] -> double[] or int[] -> object[]) is NOT implicit array covariance without element conversion.
        bool elementCovariantAllowed =
            elemEval.ConversionKind == TypeConversionKind.Identity ||
            (elemEval.IsAssignable && IsAllowedCollectionElementCovariance(sourceElem, targetElem));

        if (!elementCovariantAllowed)
        {
            var convKind = (elemEval.ConversionKind == TypeConversionKind.Explicit &&
                            sourceElem.WithNullability(false).Equals(targetElem.WithNullability(false)))
                ? TypeConversionKind.Explicit
                : TypeConversionKind.Unsupported;

            return Incompatible(
                sourceCollection,
                targetCollection,
                convKind,
                TypeDiagnosticCodes.IncompatibleCollectionType,
                $"Collection element type '{sourceElem.ToCanonicalString()}' is not assignable to target element type '{targetElem.ToCanonicalString()}' ({sourceCollection.ToCanonicalString()} -> {targetCollection.ToCanonicalString()}).");
        }

        if (!collectionNullabilityCompatible)
        {
            return Incompatible(
                sourceCollection,
                targetCollection,
                TypeConversionKind.Explicit,
                TypeDiagnosticCodes.IncompatibleNullability,
                $"Cannot implicitly assign nullable collection '{sourceCollection.ToCanonicalString()}' to non-nullable collection '{targetCollection.ToCanonicalString()}'.");
        }

        return new TypeCompatibilityResult
        {
            IsAssignable = true,
            ConversionKind = TypeConversionKind.Implicit,
            SourceType = sourceCollection,
            TargetType = targetCollection,
            Message = $"Collection '{sourceCollection.ToCanonicalString()}' is assignable to '{targetCollection.ToCanonicalString()}'."
        };
    }

    private static bool IsAllowedCollectionElementCovariance(
        AutomationTypeDescriptor sourceElem,
        AutomationTypeDescriptor targetElem)
    {
        // 1. Same base type with nullable widening (e.g. string -> string?, int -> int?)
        if (sourceElem.WithNullability(false).Equals(targetElem.WithNullability(false)))
        {
            return !sourceElem.IsNullable || targetElem.IsNullable;
        }

        // 2. Reference-semantic element (string, bytes, structured, or nested collection) -> object / object?
        if (targetElem.Kind == AutomationTypeKind.Primitive &&
            string.Equals(targetElem.TypeId, AutomationTypeIdentifiers.Object, StringComparison.OrdinalIgnoreCase) &&
            sourceElem.IsReferenceSemantic)
        {
            return !sourceElem.IsNullable || targetElem.IsNullable;
        }

        // 3. Nested collections where inner elements are covariant
        if (sourceElem.Kind == AutomationTypeKind.Collection && targetElem.Kind == AutomationTypeKind.Collection)
        {
            return (!sourceElem.IsNullable || targetElem.IsNullable) &&
                   IsAllowedCollectionElementCovariance(sourceElem.ElementType!, targetElem.ElementType!);
        }

        // 4. Structured type with compatible schema version
        if (sourceElem.Kind == AutomationTypeKind.Structured && targetElem.Kind == AutomationTypeKind.Structured)
        {
            return EvaluateStructuredCompatibility(
                sourceElem,
                targetElem,
                !sourceElem.IsNullable || targetElem.IsNullable).IsAssignable;
        }

        return false;
    }

    private static TypeCompatibilityResult EvaluateStructuredCompatibility(
        AutomationTypeDescriptor sourceType,
        AutomationTypeDescriptor targetType,
        bool nullabilityCompatible)
    {
        // Must have the same canonical TypeId (service/<serviceId>/<typeName>)
        if (!string.Equals(sourceType.TypeId, targetType.TypeId, StringComparison.OrdinalIgnoreCase))
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Unsupported,
                TypeDiagnosticCodes.IncompatibleCustomType,
                $"Structured type '{sourceType.ToCanonicalString()}' is not compatible with '{targetType.ToCanonicalString()}'.");
        }

        // Check schema version compatibility if both specify versions
        if (!string.IsNullOrEmpty(sourceType.SchemaVersion) && !string.IsNullOrEmpty(targetType.SchemaVersion))
        {
            if (!AutoCore.PackageFormatVersionNumber.TryParse(sourceType.SchemaVersion, out var srcVer) ||
                !AutoCore.PackageFormatVersionNumber.TryParse(targetType.SchemaVersion, out var tgtVer))
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Unsupported,
                    TypeDiagnosticCodes.UnsupportedTypeVersion,
                    $"Invalid schema version in structured type comparison: '{sourceType.SchemaVersion}' vs '{targetType.SchemaVersion}'.");
            }

            // Major version must match, and source minor version must be >= target minor version
            if (srcVer.Major != tgtVer.Major || srcVer.Minor < tgtVer.Minor)
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Unsupported,
                    TypeDiagnosticCodes.UnsupportedTypeVersion,
                    $"Structured type '{sourceType.TypeId}' schema version '{srcVer}' is incompatible with target version '{tgtVer}'.");
            }
        }

        if (!nullabilityCompatible)
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Explicit,
                TypeDiagnosticCodes.IncompatibleNullability,
                $"Cannot implicitly assign nullable structured type '{sourceType.ToCanonicalString()}' to non-nullable '{targetType.ToCanonicalString()}'.");
        }

        return new TypeCompatibilityResult
        {
            IsAssignable = true,
            ConversionKind = TypeConversionKind.Implicit,
            SourceType = sourceType,
            TargetType = targetType,
            Message = $"Structured type '{sourceType.ToCanonicalString()}' is compatible with '{targetType.ToCanonicalString()}'."
        };
    }

    private static TypeCompatibilityResult EvaluatePrimitiveCompatibility(
        AutomationTypeDescriptor sourceType,
        AutomationTypeDescriptor targetType,
        bool nullabilityCompatible)
    {
        string srcId = sourceType.TypeId.ToLowerInvariant();
        string tgtId = targetType.TypeId.ToLowerInvariant();

        // Check lossless numeric widening:
        // int -> long, int -> double, long -> double
        bool isNumericWidening =
            (srcId == AutomationTypeIdentifiers.Integer && tgtId == AutomationTypeIdentifiers.Long) ||
            (srcId == AutomationTypeIdentifiers.Integer && tgtId == AutomationTypeIdentifiers.Double) ||
            (srcId == AutomationTypeIdentifiers.Long && tgtId == AutomationTypeIdentifiers.Double);

        if (isNumericWidening)
        {
            if (nullabilityCompatible)
            {
                return new TypeCompatibilityResult
                {
                    IsAssignable = true,
                    ConversionKind = TypeConversionKind.Implicit,
                    SourceType = sourceType,
                    TargetType = targetType,
                    Message = $"Numeric type '{sourceType.ToCanonicalString()}' widens implicitly to '{targetType.ToCanonicalString()}'."
                };
            }
            else
            {
                return Incompatible(
                    sourceType,
                    targetType,
                    TypeConversionKind.Explicit,
                    TypeDiagnosticCodes.IncompatibleNullability,
                    $"Cannot implicitly widen nullable numeric type '{sourceType.ToCanonicalString()}' to non-nullable '{targetType.ToCanonicalString()}'.");
            }
        }

        // Check catalog of supported EXPLICIT conversions:
        // 1. Numeric narrowing: double -> long, double -> int, long -> int
        bool isNumericNarrowing =
            (srcId == AutomationTypeIdentifiers.Double && (tgtId == AutomationTypeIdentifiers.Long || tgtId == AutomationTypeIdentifiers.Integer)) ||
            (srcId == AutomationTypeIdentifiers.Long && tgtId == AutomationTypeIdentifiers.Integer);

        // 2. String parsing conversions: string -> int, string -> long, string -> double, string -> bool, string -> datetime
        bool isStringParseConversion =
            srcId == AutomationTypeIdentifiers.String &&
            (tgtId == AutomationTypeIdentifiers.Integer ||
             tgtId == AutomationTypeIdentifiers.Long ||
             tgtId == AutomationTypeIdentifiers.Double ||
             tgtId == AutomationTypeIdentifiers.Boolean ||
             tgtId == AutomationTypeIdentifiers.DateTime);

        // 3. Formatting to string: int/long/double/bool/datetime -> string
        bool isToStringConversion =
            tgtId == AutomationTypeIdentifiers.String &&
            (srcId == AutomationTypeIdentifiers.Integer ||
             srcId == AutomationTypeIdentifiers.Long ||
             srcId == AutomationTypeIdentifiers.Double ||
             srcId == AutomationTypeIdentifiers.Boolean ||
             srcId == AutomationTypeIdentifiers.DateTime);

        if (isNumericNarrowing || isStringParseConversion || isToStringConversion)
        {
            return Incompatible(
                sourceType,
                targetType,
                TypeConversionKind.Explicit,
                TypeDiagnosticCodes.IncompatibleType,
                $"Type '{sourceType.ToCanonicalString()}' cannot be implicitly assigned to '{targetType.ToCanonicalString()}', but an explicit conversion is supported.");
        }

        // All other primitive combinations (e.g. int -> bool, bool -> int, bytes -> int, datetime -> double) are UNSUPPORTED
        return Incompatible(
            sourceType,
            targetType,
            TypeConversionKind.Unsupported,
            TypeDiagnosticCodes.IncompatibleType,
            $"Type '{sourceType.ToCanonicalString()}' is incompatible with target type '{targetType.ToCanonicalString()}'.");
    }

    private static TypeCompatibilityResult Incompatible(
        AutomationTypeDescriptor sourceType,
        AutomationTypeDescriptor targetType,
        TypeConversionKind conversionKind,
        string diagnosticCode,
        string message) =>
        new()
        {
            IsAssignable = false,
            ConversionKind = conversionKind,
            SourceType = sourceType,
            TargetType = targetType,
            DiagnosticCode = diagnosticCode,
            Message = message
        };
}
