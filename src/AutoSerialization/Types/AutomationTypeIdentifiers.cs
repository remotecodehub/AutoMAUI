using System.Text.RegularExpressions;
using AutoPackages.Abstractions.Metadata;

namespace AutoSerialization;

/// <summary>
/// Defines canonical type identifiers, naming policies, and syntax validation rules for the
/// AutoMAUI platform-independent type system (Issue #10).
/// </summary>
/// <remarks>
/// <para>
/// Architectural invariant:
/// <b>type identity != CLR type identity != assembly identity != package identity</b>.
/// </para>
/// <para>
/// All primitive identifiers align with <see cref="PublicTypeIdentifiers"/> in <c>AutoPackages.Abstractions</c>.
/// Structured custom types use the canonical prefix <c>service/&lt;service-id&gt;/&lt;type-id&gt;</c>
/// (with optional <c>@&lt;schema-version&gt;</c> when serialized as a compact token).
/// CLR assembly-qualified names (containing <c>Version=</c>, <c>Culture=</c>, <c>PublicKeyToken=</c>, or commas)
/// are strictly prohibited as canonical type identities.
/// </para>
/// </remarks>
public static class AutomationTypeIdentifiers
{
    /// <summary>Canonical identifier for UTF-8 string values (<c>"string"</c>).</summary>
    public const string String = PublicTypeIdentifiers.String;

    /// <summary>Canonical identifier for 32-bit signed integer values (<c>"int"</c>).</summary>
    public const string Integer = PublicTypeIdentifiers.Integer;

    /// <summary>Canonical identifier for 64-bit signed integer values (<c>"long"</c>).</summary>
    public const string Long = PublicTypeIdentifiers.Long;

    /// <summary>Canonical identifier for double-precision floating-point values (<c>"double"</c>).</summary>
    public const string Double = PublicTypeIdentifiers.Double;

    /// <summary>Canonical identifier for boolean truth values (<c>"bool"</c>).</summary>
    public const string Boolean = PublicTypeIdentifiers.Boolean;

    /// <summary>Canonical identifier for date and timestamp values (<c>"datetime"</c>).</summary>
    public const string DateTime = PublicTypeIdentifiers.DateTime;

    /// <summary>Canonical identifier for binary byte arrays (<c>"bytes"</c>).</summary>
    public const string Binary = PublicTypeIdentifiers.Binary;

    /// <summary>Canonical identifier for arbitrary structured objects or dynamic JSON payloads (<c>"object"</c>).</summary>
    public const string Object = PublicTypeIdentifiers.Object;

    /// <summary>Canonical identifier representing the absence of a value (<c>"void"</c>).</summary>
    public const string Void = PublicTypeIdentifiers.Void;

    /// <summary>Canonical identifier representing the type of a literal null value (<c>"null"</c>).</summary>
    public const string Null = "null";

    /// <summary>Canonical identifier for collection descriptors when represented in expanded form (<c>"collection"</c>).</summary>
    public const string Collection = "collection";

    /// <summary>Prefix for service-qualified structured custom types (<c>"service/"</c>).</summary>
    public const string ServiceTypePrefix = "service/";

    /// <summary>Optional prefix for primitive types (<c>"primitive/"</c>), normalized to bare primitive names.</summary>
    public const string PrimitivePrefix = "primitive/";

    private static readonly Regex SegmentRegex = new(
        @"^[A-Za-z0-9_]+([A-Za-z0-9_.-]*[A-Za-z0-9_]+)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// All standard built-in primitive value type identifiers (excluding <c>void</c> and <c>null</c>).
    /// Case-insensitive lookup; canonical form is lowercase.
    /// </summary>
    public static readonly IReadOnlySet<string> PrimitiveValueTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        String,
        Integer,
        Long,
        Double,
        Boolean,
        DateTime,
        Binary,
        Object
    };

    /// <summary>
    /// Built-in value types that have value-type semantics (non-reference types in the automation domain).
    /// Note: in the automation type system, both value types and reference types (<c>string</c>, <c>bytes</c>, <c>object</c>)
    /// have explicit nullability controlled by <see cref="AutomationTypeDescriptor.IsNullable"/>.
    /// </summary>
    public static readonly IReadOnlySet<string> ValueSemanticPrimitives = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Integer,
        Long,
        Double,
        Boolean,
        DateTime
    };

    /// <summary>
    /// Built-in types that have reference-type semantics (<c>string</c>, <c>bytes</c>, <c>object</c>).
    /// Even though they are reference types in CLR, the automation type system enforces strict explicit nullability:
    /// <c>string</c> is non-nullable and rejects <c>null</c>, while <c>string?</c> is nullable and accepts <c>null</c>.
    /// </summary>
    public static readonly IReadOnlySet<string> ReferenceSemanticPrimitives = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        String,
        Binary,
        Object
    };

    /// <summary>
    /// Determines whether the identifier is a recognized built-in primitive value type.
    /// </summary>
    public static bool IsPrimitiveValueType(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && PrimitiveValueTypes.Contains(identifier.Trim());

    /// <summary>
    /// Determines whether the identifier contains forbidden CLR assembly-qualified type syntax
    /// (such as <c>Version=</c>, <c>Culture=</c>, <c>PublicKeyToken=</c>, commas, or backticks).
    /// </summary>
    public static bool IsClrAssemblyQualified(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return false;
        }

        return identifier.Contains(',', StringComparison.Ordinal) ||
               identifier.Contains("Version=", StringComparison.OrdinalIgnoreCase) ||
               identifier.Contains("Culture=", StringComparison.OrdinalIgnoreCase) ||
               identifier.Contains("PublicKeyToken=", StringComparison.OrdinalIgnoreCase) ||
               identifier.Contains('`', StringComparison.Ordinal) ||
               identifier.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
               identifier.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Normalizes a known primitive or alias identifier to its canonical lowercase identifier,
    /// or returns <c>null</c> if it is not a recognized primitive or built-in keyword.
    /// </summary>
    public static string? TryNormalizeBuiltInIdentifier(string? rawIdentifier)
    {
        if (string.IsNullOrWhiteSpace(rawIdentifier))
        {
            return null;
        }

        string trimmed = rawIdentifier.Trim();
        if (trimmed.StartsWith(PrimitivePrefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[PrimitivePrefix.Length..];
        }

        return trimmed.ToLowerInvariant() switch
        {
            "string" => String,
            "int" or "integer" or "int32" => Integer,
            "long" or "int64" => Long,
            "double" or "float" or "decimal" or "number" => Double,
            "bool" or "boolean" => Boolean,
            "datetime" or "date" or "timestamp" => DateTime,
            "bytes" or "binary" or "byte[]" => Binary,
            "object" or "json" or "any" => Object,
            "void" => Void,
            "null" => Null,
            _ => null
        };
    }

    /// <summary>
    /// Validates whether a service-qualified custom type identifier (<c>service/&lt;service-id&gt;/&lt;type-id&gt;</c>)
    /// is syntactically valid and extracts its <c>serviceId</c> and <c>typeName</c>.
    /// </summary>
    public static bool TryParseStructuredIdentifier(
        string? typeId,
        out string serviceId,
        out string typeName)
    {
        serviceId = string.Empty;
        typeName = string.Empty;

        if (string.IsNullOrWhiteSpace(typeId))
        {
            return false;
        }

        string trimmed = typeId.Trim();
        if (IsClrAssemblyQualified(trimmed))
        {
            return false;
        }

        if (!trimmed.StartsWith(ServiceTypePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string remainder = trimmed[ServiceTypePrefix.Length..];
        var parts = remainder.Split('/');
        if (parts.Length != 2)
        {
            return false;
        }

        string rawServiceId = parts[0].Trim();
        string rawTypeName = parts[1].Trim();

        if (!IsValidIdentifierSegment(rawServiceId) || !IsValidIdentifierSegment(rawTypeName))
        {
            return false;
        }

        serviceId = rawServiceId;
        typeName = rawTypeName;
        return true;
    }

    /// <summary>
    /// Formats a canonical structured type identifier from a service ID and local type name.
    /// </summary>
    public static string FormatStructuredIdentifier(string serviceId, string typeName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(typeName);

        string s = serviceId.Trim();
        string t = typeName.Trim();

        if (!IsValidIdentifierSegment(s))
        {
            throw new ArgumentException($"Invalid service identifier '{serviceId}'.", nameof(serviceId));
        }

        if (!IsValidIdentifierSegment(t))
        {
            throw new ArgumentException($"Invalid structured type name '{typeName}'.", nameof(typeName));
        }

        return $"{ServiceTypePrefix}{s}/{t}";
    }

    /// <summary>
    /// Checks whether a single segment (serviceId or typeName) satisfies identifier naming rules.
    /// </summary>
    public static bool IsValidIdentifierSegment(string? segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return false;
        }

        if (segment.Length > 128 || segment.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        return SegmentRegex.IsMatch(segment);
    }
}

