using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AutoSerialization;

/// <summary>
/// Provides canonical variable identifier validation, <see cref="AutomationTypeDescriptor"/> resolution,
/// runtime value validation, and value coercion for automation variables (Issue #4).
/// </summary>
public static partial class VariableTypeHelper
{
    private const int MaxIdentifierLength = 128;

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex(@"^\$(?:env:|{env:)([A-Za-z_][A-Za-z0-9_]*)}?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex InlineEnvReferencePattern();

    /// <summary>
    /// Validates whether the provided string is a valid automation variable or environment variable identifier.
    /// </summary>
    public static bool IsValidIdentifier(string? identifier) =>
        !string.IsNullOrWhiteSpace(identifier) &&
        identifier.Length <= MaxIdentifierLength &&
        IdentifierPattern().IsMatch(identifier);

    /// <summary>
    /// Checks whether a string value uses inline environment reference syntax (<c>$env:VAR_NAME</c> or <c>${env:VAR_NAME}</c>)
    /// and extracts the referenced environment variable name.
    /// </summary>
    public static bool TryExtractInlineEnvironmentReference(string? text, out string envName)
    {
        envName = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        var match = InlineEnvReferencePattern().Match(trimmed);
        if (match.Success)
        {
            envName = match.Groups[1].Value;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether a string starts with an inline environment prefix (<c>$env:</c> or <c>${env:</c>)
    /// even if the variable name itself is malformed.
    /// </summary>
    public static bool StartsWithEnvironmentPrefix(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string trimmed = text.Trim();
        return trimmed.StartsWith("$env:", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("${env:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Resolves a variable declaration's type string into a canonical <see cref="AutomationTypeDescriptor"/>.
    /// Rejects <c>void</c>, standalone <c>null</c>, and unknown types.
    /// </summary>
    public static bool TryResolveVariableType(
        string? typeText,
        out AutomationTypeDescriptor descriptor,
        IReadOnlySet<string>? customAllowedAliases = null)
    {
        descriptor = AutomationTypeDescriptor.Unknown(typeText ?? string.Empty);
        if (string.IsNullOrWhiteSpace(typeText))
        {
            return false;
        }

        string trimmed = typeText.Trim();
        bool isNullableSuffix = trimmed.EndsWith('?');
        string core = isNullableSuffix ? trimmed[..^1].Trim() : trimmed;

        // Legacy/schema alias support ("array", "list", "json", "guid") checked first before TryParse
        if (string.Equals(core, "array", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(core, "list", StringComparison.OrdinalIgnoreCase))
        {
            var col = AutomationTypeDescriptor.CollectionOf(AutomationTypeDescriptor.Object, isNullableSuffix);
            descriptor = col;
            return true;
        }

        if (string.Equals(core, "json", StringComparison.OrdinalIgnoreCase))
        {
            descriptor = isNullableSuffix
                ? AutomationTypeDescriptor.NullableObject
                : AutomationTypeDescriptor.Object;
            return true;
        }

        if (string.Equals(core, "guid", StringComparison.OrdinalIgnoreCase))
        {
            descriptor = isNullableSuffix
                ? AutomationTypeDescriptor.NullableString
                : AutomationTypeDescriptor.String;
            return true;
        }

        // Canonical Issue #10 parser
        if (AutomationTypeDescriptor.TryParse(trimmed, out var parsed) && parsed is not null)
        {
            if (parsed.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null)
            {
                descriptor = parsed;
                return false;
            }

            if (parsed.Kind != AutomationTypeKind.Unknown)
            {
                descriptor = parsed;
                return true;
            }
        }

        // Custom allowed aliases fallback for unrecognized custom tokens
        if (customAllowedAliases != null && customAllowedAliases.Contains(trimmed))
        {
            descriptor = isNullableSuffix
                ? AutomationTypeDescriptor.NullableObject
                : AutomationTypeDescriptor.Object;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Validates and normalizes a literal, default, or runtime value against a target <see cref="AutomationTypeDescriptor"/>.
    /// </summary>
    public static bool TryValidateAndNormalizeValue(
        object? value,
        AutomationTypeDescriptor targetType,
        out object? normalizedValue,
        out string? errorReason,
        string? rawDeclaredType = null)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        normalizedValue = null;
        errorReason = null;

        if (targetType.Kind is AutomationTypeKind.Void or AutomationTypeKind.Null or AutomationTypeKind.Unknown)
        {
            errorReason = $"Type '{targetType.ToCanonicalString()}' cannot hold variable values.";
            return false;
        }

        object? unwrapped = UnwrapJsonElement(value);

        if (unwrapped is null)
        {
            if (targetType.IsNullable)
            {
                normalizedValue = null;
                return true;
            }

            errorReason = $"Null value is not assignable to non-nullable variable type '{targetType.ToCanonicalString()}'.";
            return false;
        }

        // Special check for legacy "guid" alias when rawDeclaredType is "guid" or "guid?"
        if (!string.IsNullOrWhiteSpace(rawDeclaredType))
        {
            string coreAlias = rawDeclaredType.Trim().TrimEnd('?');
            if (string.Equals(coreAlias, "guid", StringComparison.OrdinalIgnoreCase))
            {
                if (unwrapped is Guid g)
                {
                    normalizedValue = g.ToString("D", CultureInfo.InvariantCulture);
                    return true;
                }

                if (unwrapped is string gs && Guid.TryParse(gs, out var parsedGuid))
                {
                    normalizedValue = parsedGuid.ToString("D", CultureInfo.InvariantCulture);
                    return true;
                }

                errorReason = $"Value is not a valid GUID string for declared type '{rawDeclaredType}'.";
                return false;
            }
        }

        if (targetType.Kind == AutomationTypeKind.Primitive)
        {
            switch (targetType.TypeId)
            {
                case AutomationTypeIdentifiers.String:
                    if (unwrapped is string s)
                    {
                        normalizedValue = s;
                        return true;
                    }
                    errorReason = $"Expected a 'string' value, but received '{unwrapped.GetType().Name}'.";
                    return false;

                case AutomationTypeIdentifiers.Integer:
                    if (TryCoerceToInt32(unwrapped, out int intVal))
                    {
                        normalizedValue = intVal;
                        return true;
                    }
                    errorReason = $"Expected a 32-bit integer ('int') value, but received '{DescribeValueKind(unwrapped)}'.";
                    return false;

                case AutomationTypeIdentifiers.Long:
                    if (TryCoerceToInt64(unwrapped, out long longVal))
                    {
                        normalizedValue = longVal;
                        return true;
                    }
                    errorReason = $"Expected a 64-bit integer ('long') value, but received '{DescribeValueKind(unwrapped)}'.";
                    return false;

                case AutomationTypeIdentifiers.Double:
                    if (TryCoerceToDouble(unwrapped, out double doubleVal))
                    {
                        normalizedValue = doubleVal;
                        return true;
                    }
                    errorReason = $"Expected a floating-point ('double') value, but received '{DescribeValueKind(unwrapped)}'.";
                    return false;

                case AutomationTypeIdentifiers.Boolean:
                    if (unwrapped is bool b)
                    {
                        normalizedValue = b;
                        return true;
                    }
                    errorReason = $"Expected a boolean ('bool') value, but received '{DescribeValueKind(unwrapped)}'.";
                    return false;

                case AutomationTypeIdentifiers.DateTime:
                    if (unwrapped is DateTimeOffset dto)
                    {
                        normalizedValue = dto;
                        return true;
                    }
                    if (unwrapped is DateTime dt)
                    {
                        normalizedValue = new DateTimeOffset(dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt);
                        return true;
                    }
                    if (unwrapped is string dtStr &&
                        !string.IsNullOrWhiteSpace(dtStr) &&
                        DateTimeOffset.TryParse(dtStr, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedDto))
                    {
                        normalizedValue = parsedDto;
                        return true;
                    }
                    errorReason = "Expected an ISO-8601 'datetime' value.";
                    return false;

                case AutomationTypeIdentifiers.Binary:
                    if (unwrapped is byte[] bytes)
                    {
                        normalizedValue = bytes;
                        return true;
                    }
                    if (unwrapped is string base64Str)
                    {
                        Span<byte> buffer = new byte[((base64Str.Length * 3) + 3) / 4];
                        if (Convert.TryFromBase64String(base64Str, buffer, out int bytesWritten))
                        {
                            normalizedValue = buffer[..bytesWritten].ToArray();
                            return true;
                        }
                    }
                    errorReason = "Expected a 'bytes' (byte[] or valid Base64 string) value.";
                    return false;

                case AutomationTypeIdentifiers.Object:
                    normalizedValue = unwrapped;
                    return true;
            }
        }

        switch (targetType.Kind)
        {
            case AutomationTypeKind.Collection:
                if (unwrapped is string or byte[] or IDictionary)
                {
                    errorReason = $"Expected a collection value for '{targetType.ToCanonicalString()}', but received '{DescribeValueKind(unwrapped)}'.";
                    return false;
                }

                if (unwrapped is IEnumerable enumerable)
                {
                    var elementType = targetType.ElementType ?? AutomationTypeDescriptor.Object;
                    var normalizedList = new List<object?>();
                    int index = 0;
                    foreach (object? item in enumerable)
                    {
                        if (!TryValidateAndNormalizeValue(item, elementType, out var normItem, out var itemErr))
                        {
                            errorReason = $"Collection element at index {index} is incompatible with '{elementType.ToCanonicalString()}': {itemErr}";
                            return false;
                        }
                        normalizedList.Add(normItem);
                        index++;
                    }

                    normalizedValue = normalizedList;
                    return true;
                }

                errorReason = $"Expected a collection value for '{targetType.ToCanonicalString()}', but received '{DescribeValueKind(unwrapped)}'.";
                return false;

            case AutomationTypeKind.Structured:
                if (unwrapped is IDictionary<string, object?> dict)
                {
                    normalizedValue = dict;
                    return true;
                }
                if (unwrapped is IDictionary legacyDict)
                {
                    var converted = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (DictionaryEntry entry in legacyDict)
                    {
                        if (entry.Key is string key)
                        {
                            converted[key] = entry.Value;
                        }
                    }
                    normalizedValue = converted;
                    return true;
                }
                // Allow strongly-typed non-primitive CLR objects when passed in-memory
                if (unwrapped is not string && !unwrapped.GetType().IsPrimitive && unwrapped is not decimal && unwrapped is not IEnumerable)
                {
                    normalizedValue = unwrapped;
                    return true;
                }

                errorReason = $"Expected a structured object compatible with '{targetType.ToCanonicalString()}', but received '{DescribeValueKind(unwrapped)}'.";
                return false;

            default:
                errorReason = $"Unsupported variable type '{targetType.ToCanonicalString()}'.";
                return false;
        }
    }

    /// <summary>
    /// Infers the runtime <see cref="AutomationTypeDescriptor"/> of a CLR or normalized value.
    /// </summary>
    public static AutomationTypeDescriptor InferValueType(object? value)
    {
        object? unwrapped = UnwrapJsonElement(value);
        if (unwrapped is null)
        {
            return AutomationTypeDescriptor.Null;
        }

        return unwrapped switch
        {
            string => AutomationTypeDescriptor.String,
            bool => AutomationTypeDescriptor.Boolean,
            int or short or sbyte or byte => AutomationTypeDescriptor.Integer,
            long => AutomationTypeDescriptor.Long,
            double or float or decimal => AutomationTypeDescriptor.Double,
            DateTimeOffset or DateTime => AutomationTypeDescriptor.DateTime,
            byte[] => AutomationTypeDescriptor.Binary,
            IDictionary<string, object?> => AutomationTypeDescriptor.Object,
            IEnumerable enumerable => InferCollectionType(enumerable),
            _ => AutomationTypeDescriptor.Object
        };
    }

    /// <summary>
    /// Returns the deterministic default value for a type when an optional variable is declared without an explicit initial/default value.
    /// Nullable types default to <c>null</c>; non-nullable primitive/collection types default to their canonical zero/empty value.
    /// </summary>
    public static object? GetCanonicalDefaultValue(AutomationTypeDescriptor type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.IsNullable)
        {
            return null;
        }

        if (type.Kind == AutomationTypeKind.Primitive)
        {
            return type.TypeId switch
            {
                AutomationTypeIdentifiers.String => string.Empty,
                AutomationTypeIdentifiers.Integer => 0,
                AutomationTypeIdentifiers.Long => 0L,
                AutomationTypeIdentifiers.Double => 0.0d,
                AutomationTypeIdentifiers.Boolean => false,
                AutomationTypeIdentifiers.DateTime => DateTimeOffset.UnixEpoch,
                AutomationTypeIdentifiers.Binary => Array.Empty<byte>(),
                AutomationTypeIdentifiers.Object => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                _ => null
            };
        }

        return type.Kind switch
        {
            AutomationTypeKind.Collection => new List<object?>(),
            AutomationTypeKind.Structured => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
            _ => null
        };
    }

    /// <summary>
    /// Unwraps a <see cref="JsonElement"/> into its corresponding CLR primitive, list, or dictionary representation.
    /// </summary>
    public static object? UnwrapJsonElement(object? value)
    {
        if (value is not JsonElement element)
        {
            return value;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt32(out int i)
                ? i
                : element.TryGetInt64(out long l)
                    ? l
                    : element.GetDouble(),
            JsonValueKind.Array => element.EnumerateArray().Select(e => UnwrapJsonElement(e)).ToList(),
            JsonValueKind.Object => element.EnumerateObject()
                .ToDictionary(p => p.Name, p => UnwrapJsonElement(p.Value), StringComparer.OrdinalIgnoreCase),
            _ => value
        };
    }

    private static AutomationTypeDescriptor InferCollectionType(IEnumerable enumerable)
    {
        AutomationTypeDescriptor? commonElement = null;
        foreach (object? item in enumerable)
        {
            var itemType = InferValueType(item);
            if (commonElement is null)
            {
                commonElement = itemType;
            }
            else if (commonElement != itemType)
            {
                if (AutomationTypeCompatibility.Evaluate(itemType, commonElement).IsAssignable)
                {
                    continue;
                }
                if (AutomationTypeCompatibility.Evaluate(commonElement, itemType).IsAssignable)
                {
                    commonElement = itemType;
                    continue;
                }

                commonElement = item is null || commonElement.IsNullable
                    ? AutomationTypeDescriptor.NullableObject
                    : AutomationTypeDescriptor.Object;
            }
        }

        if (commonElement is null || commonElement.Kind == AutomationTypeKind.Null)
        {
            commonElement = AutomationTypeDescriptor.Object;
        }

        return AutomationTypeDescriptor.CollectionOf(commonElement);
    }

    private static bool TryCoerceToInt32(object value, out int result)
    {
        switch (value)
        {
            case int i:
                result = i;
                return true;
            case short s:
                result = s;
                return true;
            case sbyte sb:
                result = sb;
                return true;
            case byte b:
                result = b;
                return true;
            case long l when l >= int.MinValue && l <= int.MaxValue:
                result = (int)l;
                return true;
            case double d when double.IsFinite(d) && Math.Truncate(d) == d && d >= int.MinValue && d <= int.MaxValue:
                result = (int)d;
                return true;
            case decimal dec when decimal.Truncate(dec) == dec && dec >= int.MinValue && dec <= int.MaxValue:
                result = (int)dec;
                return true;
            default:
                result = 0;
                return false;
        }
    }

    private static bool TryCoerceToInt64(object value, out long result)
    {
        switch (value)
        {
            case long l:
                result = l;
                return true;
            case int i:
                result = i;
                return true;
            case short s:
                result = s;
                return true;
            case sbyte sb:
                result = sb;
                return true;
            case byte b:
                result = b;
                return true;
            case double d when double.IsFinite(d) && Math.Truncate(d) == d && d >= long.MinValue && d <= long.MaxValue:
                result = (long)d;
                return true;
            case decimal dec when decimal.Truncate(dec) == dec && dec >= long.MinValue && dec <= long.MaxValue:
                result = (long)dec;
                return true;
            default:
                result = 0L;
                return false;
        }
    }

    private static bool TryCoerceToDouble(object value, out double result)
    {
        switch (value)
        {
            case double d when double.IsFinite(d):
                result = d;
                return true;
            case float f when float.IsFinite(f):
                result = f;
                return true;
            case decimal dec:
                result = (double)dec;
                return true;
            case int i:
                result = i;
                return true;
            case long l:
                result = l;
                return true;
            case short s:
                result = s;
                return true;
            case byte b:
                result = b;
                return true;
            default:
                result = 0.0;
                return false;
        }
    }

    private static string DescribeValueKind(object value) => value switch
    {
        string => "string",
        bool => "bool",
        int => "int",
        long => "long",
        double or float or decimal => "double",
        IEnumerable => "collection",
        _ => value.GetType().Name
    };
}
