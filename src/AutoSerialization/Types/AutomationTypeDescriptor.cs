using System.Text.Json.Serialization;
using AutoPackages.Abstractions.Metadata;

namespace AutoSerialization;

/// <summary>
/// Platform-independent, immutable, and serializable representation of a type in the AutoMAUI type system (Issue #10).
/// Represents primitive types, nullable types, collections (including nested or nullable elements),
/// structured custom types from third-party plugins, <c>void</c>, and the <c>null</c> literal type.
/// </summary>
/// <remarks>
/// <para>
/// Architectural separation:
/// <b>type identity != CLR type identity != assembly identity != package identity</b>.
/// </para>
/// <para>
/// Distinguishes clearly between the <i>type of a value</i> (e.g. <c>string</c> vs <c>string?</c>)
/// and a <i>null value</i> (<see cref="Null"/>, where <see cref="Kind"/> is <see cref="AutomationTypeKind.Null"/>)
/// without executing runtime values.
/// </para>
/// </remarks>
[JsonConverter(typeof(AutomationTypeDescriptorJsonConverter))]
public sealed record AutomationTypeDescriptor : IEquatable<AutomationTypeDescriptor>
{
    /// <summary>
    /// Gets the canonical type identifier (e.g. <c>"string"</c>, <c>"int"</c>, <c>"collection"</c>,
    /// <c>"service/Acme.Pdf/InvoiceRecord"</c>, <c>"void"</c>, <c>"null"</c>).
    /// </summary>
    public string TypeId { get; init; } = string.Empty;

    /// <summary>
    /// Gets the classification of this type descriptor.
    /// </summary>
    public AutomationTypeKind Kind { get; init; } = AutomationTypeKind.Primitive;

    /// <summary>
    /// Gets a value indicating whether values of this type may be <c>null</c>.
    /// Applies uniformly to both value-semantic primitives (<c>int?</c>) and reference-semantic types
    /// (<c>string?</c>, <c>int[]?</c>, <c>service/Acme/Invoice?</c>).
    /// </summary>
    public bool IsNullable { get; init; }

    /// <summary>
    /// Gets the element type descriptor when <see cref="Kind"/> is <see cref="AutomationTypeKind.Collection"/>.
    /// Null for non-collection types.
    /// </summary>
    public AutomationTypeDescriptor? ElementType { get; init; }

    /// <summary>
    /// Gets the owning service identifier when <see cref="Kind"/> is <see cref="AutomationTypeKind.Structured"/>.
    /// </summary>
    public string? ServiceId { get; init; }

    /// <summary>
    /// Gets the local type name within the service when <see cref="Kind"/> is <see cref="AutomationTypeKind.Structured"/>.
    /// </summary>
    public string? TypeName { get; init; }

    /// <summary>
    /// Gets the optional schema version (formatted as <c>&lt;major&gt;.&lt;minor&gt;</c>) for structured types.
    /// </summary>
    public string? SchemaVersion { get; init; }

    // -----------------------------------------------------------------
    // Singleton instances for common built-in types
    // -----------------------------------------------------------------

    /// <summary>Non-nullable <c>string</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor String = Primitive(AutomationTypeIdentifiers.String, false);

    /// <summary>Nullable <c>string?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableString = Primitive(AutomationTypeIdentifiers.String, true);

    /// <summary>Non-nullable <c>int</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Integer = Primitive(AutomationTypeIdentifiers.Integer, false);

    /// <summary>Nullable <c>int?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableInteger = Primitive(AutomationTypeIdentifiers.Integer, true);

    /// <summary>Non-nullable <c>long</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Long = Primitive(AutomationTypeIdentifiers.Long, false);

    /// <summary>Nullable <c>long?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableLong = Primitive(AutomationTypeIdentifiers.Long, true);

    /// <summary>Non-nullable <c>double</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Double = Primitive(AutomationTypeIdentifiers.Double, false);

    /// <summary>Nullable <c>double?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableDouble = Primitive(AutomationTypeIdentifiers.Double, true);

    /// <summary>Non-nullable <c>bool</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Boolean = Primitive(AutomationTypeIdentifiers.Boolean, false);

    /// <summary>Nullable <c>bool?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableBoolean = Primitive(AutomationTypeIdentifiers.Boolean, true);

    /// <summary>Non-nullable <c>datetime</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor DateTime = Primitive(AutomationTypeIdentifiers.DateTime, false);

    /// <summary>Nullable <c>datetime?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableDateTime = Primitive(AutomationTypeIdentifiers.DateTime, true);

    /// <summary>Non-nullable <c>bytes</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Binary = Primitive(AutomationTypeIdentifiers.Binary, false);

    /// <summary>Nullable <c>bytes?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableBinary = Primitive(AutomationTypeIdentifiers.Binary, true);

    /// <summary>Non-nullable <c>object</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor Object = Primitive(AutomationTypeIdentifiers.Object, false);

    /// <summary>Nullable <c>object?</c> type descriptor.</summary>
    public static readonly AutomationTypeDescriptor NullableObject = Primitive(AutomationTypeIdentifiers.Object, true);

    /// <summary>The <c>void</c> type descriptor representing no value.</summary>
    public static readonly AutomationTypeDescriptor Void = new()
    {
        TypeId = AutomationTypeIdentifiers.Void,
        Kind = AutomationTypeKind.Void,
        IsNullable = false
    };

    /// <summary>
    /// Special type descriptor representing a literal <c>null</c> value reference.
    /// Used to validate <c>null -&gt; T?</c> (valid) vs <c>null -&gt; T</c> (invalid) without executing values.
    /// </summary>
    public static readonly AutomationTypeDescriptor Null = new()
    {
        TypeId = AutomationTypeIdentifiers.Null,
        Kind = AutomationTypeKind.Null,
        IsNullable = true
    };

    // -----------------------------------------------------------------
    // Factory methods
    // -----------------------------------------------------------------

    /// <summary>
    /// Creates a primitive type descriptor.
    /// </summary>
    public static AutomationTypeDescriptor Primitive(string primitiveIdentifier, bool isNullable = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(primitiveIdentifier);
        var normalized = AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier(primitiveIdentifier);
        if (normalized == null || !AutomationTypeIdentifiers.IsPrimitiveValueType(normalized))
        {
            throw new ArgumentException($"Identifier '{primitiveIdentifier}' is not a valid primitive value type.", nameof(primitiveIdentifier));
        }

        return new AutomationTypeDescriptor
        {
            TypeId = normalized,
            Kind = AutomationTypeKind.Primitive,
            IsNullable = isNullable
        };
    }

    /// <summary>
    /// Creates a homogeneous collection type descriptor (<c>elementType[]</c> or <c>elementType[]?</c>).
    /// </summary>
    public static AutomationTypeDescriptor CollectionOf(AutomationTypeDescriptor elementType, bool isNullable = false)
    {
        ArgumentNullException.ThrowIfNull(elementType);
        if (elementType.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
        {
            throw new ArgumentException($"Cannot create a collection of element type '{elementType.ToCanonicalString()}'.", nameof(elementType));
        }

        return new AutomationTypeDescriptor
        {
            TypeId = AutomationTypeIdentifiers.Collection,
            Kind = AutomationTypeKind.Collection,
            IsNullable = isNullable,
            ElementType = elementType
        };
    }

    /// <summary>
    /// Creates a structured custom type descriptor qualified by its owning service identifier and local type name.
    /// </summary>
    public static AutomationTypeDescriptor Structured(
        string serviceId,
        string typeName,
        bool isNullable = false,
        string? schemaVersion = null)
    {
        string canonicalId = AutomationTypeIdentifiers.FormatStructuredIdentifier(serviceId, typeName);
        return new AutomationTypeDescriptor
        {
            TypeId = canonicalId,
            Kind = AutomationTypeKind.Structured,
            IsNullable = isNullable,
            ServiceId = serviceId.Trim(),
            TypeName = typeName.Trim(),
            SchemaVersion = string.IsNullOrWhiteSpace(schemaVersion) ? null : schemaVersion.Trim()
        };
    }

    /// <summary>
    /// Creates an unknown type descriptor for diagnostics when encountering an unrecognized type token.
    /// </summary>
    public static AutomationTypeDescriptor Unknown(string rawIdentifier, bool isNullable = false)
    {
        return new AutomationTypeDescriptor
        {
            TypeId = rawIdentifier?.Trim() ?? string.Empty,
            Kind = AutomationTypeKind.Unknown,
            IsNullable = isNullable
        };
    }

    /// <summary>
    /// Returns a copy of this type descriptor with the specified nullability.
    /// <c>void</c> cannot be made nullable; <c>null</c> is always nullable.
    /// </summary>
    public AutomationTypeDescriptor WithNullability(bool isNullable)
    {
        if (Kind == AutomationTypeKind.Void)
        {
            if (isNullable)
            {
                throw new InvalidOperationException("The 'void' type cannot be nullable.");
            }
            return this;
        }

        if (Kind == AutomationTypeKind.Null)
        {
            return this;
        }

        return this with { IsNullable = isNullable };
    }

    /// <summary>
    /// Indicates whether this type is a built-in value-semantic primitive (<c>int</c>, <c>long</c>, <c>double</c>, <c>bool</c>, <c>datetime</c>).
    /// </summary>
    [JsonIgnore]
    public bool IsValueSemantic =>
        Kind == AutomationTypeKind.Primitive && AutomationTypeIdentifiers.ValueSemanticPrimitives.Contains(TypeId);

    /// <summary>
    /// Indicates whether this type is a reference-semantic type (<c>string</c>, <c>bytes</c>, <c>object</c>, collections, or structured types).
    /// </summary>
    [JsonIgnore]
    public bool IsReferenceSemantic =>
        (Kind == AutomationTypeKind.Primitive && AutomationTypeIdentifiers.ReferenceSemanticPrimitives.Contains(TypeId)) ||
        Kind == AutomationTypeKind.Collection ||
        Kind == AutomationTypeKind.Structured;

    // -----------------------------------------------------------------
    // Conversion from/to AutoPackages.Abstractions.PublicTypeDescriptor
    // -----------------------------------------------------------------

    /// <summary>
    /// Converts a <see cref="PublicTypeDescriptor"/> from <c>AutoPackages.Abstractions</c> into an <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public static AutomationTypeDescriptor FromPublicTypeDescriptor(PublicTypeDescriptor publicType)
    {
        ArgumentNullException.ThrowIfNull(publicType);

        // If ElementTypeIdentifier is specified on PublicTypeDescriptor, treat as a collection of that element type
        if (!string.IsNullOrWhiteSpace(publicType.ElementTypeIdentifier))
        {
            var elementType = ParseOrUnknown(publicType.ElementTypeIdentifier);
            return CollectionOf(elementType, publicType.IsNullable);
        }

        // Otherwise parse the TypeIdentifier and apply publicType.IsNullable if not already nullable in the identifier
        var parsed = ParseOrUnknown(publicType.TypeIdentifier);
        if (parsed.Kind == AutomationTypeKind.Void || parsed.Kind == AutomationTypeKind.Null)
        {
            return parsed;
        }

        return parsed with { IsNullable = parsed.IsNullable || publicType.IsNullable };
    }

    /// <summary>
    /// Converts this <see cref="AutomationTypeDescriptor"/> into a <see cref="PublicTypeDescriptor"/>
    /// suitable for the <c>AutoPackages.Abstractions</c> boundary.
    /// </summary>
    public PublicTypeDescriptor ToPublicTypeDescriptor()
    {
        if (Kind == AutomationTypeKind.Collection && ElementType != null)
        {
            return new PublicTypeDescriptor(
                AutomationTypeIdentifiers.Object,
                IsNullable,
                ElementType.ToCanonicalString());
        }

        return new PublicTypeDescriptor(
            Kind == AutomationTypeKind.Structured ? TypeId : TypeId,
            IsNullable);
    }

    // -----------------------------------------------------------------
    // Parsing and Canonical String Formatting
    // -----------------------------------------------------------------

    /// <summary>
    /// Parses a canonical or shorthand type expression (e.g. <c>"string"</c>, <c>"int?"</c>,
    /// <c>"string[]"</c>, <c>"string?[]?"</c>, <c>"collection&lt;int&gt;"</c>,
    /// <c>"service/Acme.Pdf/InvoiceRecord@1.0?"</c>).
    /// Never throws; returns <c>false</c> if the expression is empty or syntactically malformed.
    /// </summary>
    public static bool TryParse(string? typeExpression, out AutomationTypeDescriptor descriptor)
    {
        descriptor = default!;
        if (string.IsNullOrWhiteSpace(typeExpression))
        {
            return false;
        }

        string text = typeExpression.Trim();
        if (AutomationTypeIdentifiers.IsClrAssemblyQualified(text))
        {
            return false;
        }

        // Check trailing '?' for nullability
        bool isNullable = false;
        if (text.EndsWith('?'))
        {
            isNullable = true;
            text = text[..^1].Trim();
            if (string.IsNullOrEmpty(text) || text.EndsWith('?'))
            {
                return false;
            }
        }

        // Check array suffix '[]'
        if (text.EndsWith("[]", StringComparison.Ordinal))
        {
            string elementExpr = text[..^2].Trim();
            if (string.IsNullOrEmpty(elementExpr))
            {
                return false;
            }

            // Special case: "byte[]" is an alias for primitive "bytes"
            if (string.Equals(elementExpr, "byte", StringComparison.OrdinalIgnoreCase))
            {
                descriptor = Primitive(AutomationTypeIdentifiers.Binary, isNullable);
                return true;
            }

            if (!TryParse(elementExpr, out var elementDesc))
            {
                return false;
            }

            if (elementDesc.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
            {
                return false;
            }

            descriptor = CollectionOf(elementDesc, isNullable);
            return true;
        }

        // Check generic collection<T> syntax
        if (text.StartsWith("collection<", StringComparison.OrdinalIgnoreCase) && text.EndsWith('>'))
        {
            string innerExpr = text["collection<".Length..^1].Trim();
            if (string.IsNullOrEmpty(innerExpr))
            {
                return false;
            }

            if (!TryParse(innerExpr, out var elementDesc))
            {
                return false;
            }

            if (elementDesc.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
            {
                return false;
            }

            descriptor = CollectionOf(elementDesc, isNullable);
            return true;
        }

        // Check built-in primitive, void, or null
        var normalizedBuiltIn = AutomationTypeIdentifiers.TryNormalizeBuiltInIdentifier(text);
        if (normalizedBuiltIn != null)
        {
            if (normalizedBuiltIn == AutomationTypeIdentifiers.Void)
            {
                if (isNullable)
                {
                    // void? is invalid
                    return false;
                }
                descriptor = Void;
                return true;
            }

            if (normalizedBuiltIn == AutomationTypeIdentifiers.Null)
            {
                if (isNullable)
                {
                    // null? is redundant/invalid syntax
                    return false;
                }
                descriptor = Null;
                return true;
            }

            descriptor = Primitive(normalizedBuiltIn, isNullable);
            return true;
        }

        // Check structured type: service/<service-id>/<type-id>[@<schema-version>]
        if (text.StartsWith(AutomationTypeIdentifiers.ServiceTypePrefix, StringComparison.OrdinalIgnoreCase))
        {
            string? schemaVersion = null;
            string typePath = text;

            int atIndex = text.IndexOf('@');
            if (atIndex >= 0)
            {
                typePath = text[..atIndex];
                schemaVersion = text[(atIndex + 1)..].Trim();
                if (string.IsNullOrEmpty(schemaVersion) || !AutoCore.PackageFormatVersionNumber.TryParse(schemaVersion, out _))
                {
                    return false;
                }
            }

            if (!AutomationTypeIdentifiers.TryParseStructuredIdentifier(typePath, out var serviceId, out var typeName))
            {
                return false;
            }

            descriptor = Structured(serviceId, typeName, isNullable, schemaVersion);
            return true;
        }

        // If it's a valid single identifier segment (e.g. an unrecognized type name like "customType"),
        // classify as Unknown so that validators can produce UnknownType (TYP003) instead of InvalidTypeIdentifier (TYP002).
        if (AutomationTypeIdentifiers.IsValidIdentifierSegment(text))
        {
            descriptor = Unknown(text, isNullable);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Parses a type expression into an <see cref="AutomationTypeDescriptor"/>, throwing <see cref="FormatException"/> if malformed.
    /// </summary>
    public static AutomationTypeDescriptor Parse(string typeExpression)
    {
        if (!TryParse(typeExpression, out var descriptor))
        {
            throw new FormatException($"Type expression '{typeExpression}' is not a valid AutomationTypeDescriptor.");
        }

        return descriptor;
    }

    /// <summary>
    /// Parses a type expression into an <see cref="AutomationTypeDescriptor"/>, or returns an
    /// <see cref="AutomationTypeKind.Unknown"/> descriptor if the expression is malformed or CLR assembly-qualified.
    /// Never throws; suitable for validators that report structured diagnostics.
    /// </summary>
    public static AutomationTypeDescriptor ParseOrUnknown(string? raw)
    {
        if (TryParse(raw, out var parsed))
        {
            return parsed;
        }

        return Unknown(raw ?? string.Empty);
    }

    /// <summary>
    /// Formats this type descriptor into its canonical, deterministic string representation.
    /// Examples: <c>"string"</c>, <c>"int?"</c>, <c>"string[]"</c>, <c>"string?[]?"</c>,
    /// <c>"service/Acme.Pdf/InvoiceRecord"</c>, <c>"service/Acme.Pdf/InvoiceRecord@1.0?"</c>.
    /// </summary>
    public string ToCanonicalString()
    {
        string baseRepr = Kind switch
        {
            AutomationTypeKind.Void => AutomationTypeIdentifiers.Void,
            AutomationTypeKind.Null => AutomationTypeIdentifiers.Null,
            AutomationTypeKind.Collection when ElementType != null => $"{ElementType.ToCanonicalString()}[]",
            AutomationTypeKind.Structured => !string.IsNullOrEmpty(SchemaVersion)
                ? $"{TypeId}@{SchemaVersion}"
                : TypeId,
            _ => TypeId
        };

        if (Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
        {
            return baseRepr;
        }

        return IsNullable ? $"{baseRepr}?" : baseRepr;
    }

    /// <inheritdoc/>
    public override string ToString() => ToCanonicalString();

    // -----------------------------------------------------------------
    // Equality (Case-insensitive for built-in/structured identifiers, structural for collections)
    // -----------------------------------------------------------------

    /// <inheritdoc/>
    public bool Equals(AutomationTypeDescriptor? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;

        if (Kind != other.Kind || IsNullable != other.IsNullable)
        {
            return false;
        }

        if (Kind == AutomationTypeKind.Collection)
        {
            return Equals(ElementType, other.ElementType);
        }

        if (Kind == AutomationTypeKind.Structured)
        {
            return string.Equals(TypeId, other.TypeId, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(SchemaVersion ?? string.Empty, other.SchemaVersion ?? string.Empty, StringComparison.Ordinal);
        }

        return string.Equals(TypeId, other.TypeId, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(IsNullable);
        if (Kind == AutomationTypeKind.Collection)
        {
            hash.Add(ElementType);
        }
        else
        {
            hash.Add(TypeId, StringComparer.OrdinalIgnoreCase);
            if (Kind == AutomationTypeKind.Structured && !string.IsNullOrEmpty(SchemaVersion))
            {
                hash.Add(SchemaVersion, StringComparer.Ordinal);
            }
        }
        return hash.ToHashCode();
    }
}
