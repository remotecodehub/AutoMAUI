using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Server.Domain.Manifests;

namespace AutoMAUI.Server.Infrastructure.Manifests;

/// <summary>
/// Evaluates a JSON document against a JSON Schema Draft 2020-12 schema object loaded from the canonical public manifest,
/// mapping schema violations directly to canonical AutoMAUI manifest error codes.
/// </summary>
internal static class Draft202012SchemaEvaluator
{
    /// <summary>
    /// Bounded timeout applied when evaluating schema-defined regular expression patterns.
    /// </summary>
    private static readonly TimeSpan SchemaRegexTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Evaluates <paramref name="instance"/> against <paramref name="rootSchema"/> and appends any diagnostics to <paramref name="errors"/>.
    /// </summary>
    /// <param name="instance">The candidate JSON root element.</param>
    /// <param name="rootSchema">The <c>customActionManifestSchema</c> JSON Schema Draft 2020-12 object.</param>
    /// <param name="errors">The target diagnostic list.</param>
    public static void Evaluate(
        JsonElement instance,
        JsonElement rootSchema,
        List<ManifestValidationError> errors)
    {
        EvaluateNode(instance, rootSchema, rootSchema, "$", errors, depth: 0);
    }

    /// <summary>
    /// Recursively evaluates a JSON instance element against a schema node, resolving local <c>$ref</c> pointers.
    /// </summary>
    /// <param name="instance">The current JSON instance value.</param>
    /// <param name="schema">The current schema node.</param>
    /// <param name="rootSchema">The root schema document containing <c>$defs</c>.</param>
    /// <param name="path">The JSON path for diagnostic reporting.</param>
    /// <param name="errors">The target diagnostic list.</param>
    /// <param name="depth">Current recursion depth guard.</param>
    private static void EvaluateNode(
        JsonElement instance,
        JsonElement schema,
        JsonElement rootSchema,
        string path,
        List<ManifestValidationError> errors,
        int depth)
    {
        if (depth > 32)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_LIMIT_EXCEEDED",
                path,
                "Manifest nesting depth exceeded the maximum permitted limit."));
            return;
        }

        if (schema.TryGetProperty("$ref", out var refEl) && refEl.ValueKind == JsonValueKind.String)
        {
            if (TryResolveLocalRef(rootSchema, refEl.GetString()!, out var resolved))
            {
                EvaluateNode(instance, resolved, rootSchema, path, errors, depth + 1);
            }

            return;
        }

        if (schema.TryGetProperty("type", out var typeEl) && !MatchesType(instance, typeEl))
        {
            errors.Add(new ManifestValidationError(
                MapTypeMismatchCode(path),
                path,
                $"Value at '{path}' has unexpected JSON type '{instance.ValueKind}'."));
            return;
        }

        if (schema.TryGetProperty("const", out var constEl) && !JsonElementsEqual(instance, constEl))
        {
            errors.Add(new ManifestValidationError(
                MapConstMismatchCode(path),
                path,
                $"Value at '{path}' does not match required constant '{constEl}'."));
            return;
        }

        if (schema.TryGetProperty("enum", out var enumEl) && enumEl.ValueKind == JsonValueKind.Array)
        {
            var matched = false;
            foreach (var candidate in enumEl.EnumerateArray())
            {
                if (JsonElementsEqual(instance, candidate))
                {
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                errors.Add(new ManifestValidationError(
                    MapEnumMismatchCode(path),
                    path,
                    $"Value '{instance}' at '{path}' is not an allowed value."));
            }
        }

        switch (instance.ValueKind)
        {
            case JsonValueKind.String:
                EvaluateStringKeywords(instance.GetString() ?? string.Empty, schema, path, errors);
                break;

            case JsonValueKind.Number:
                EvaluateNumberKeywords(instance, schema, path, errors);
                break;

            case JsonValueKind.Array:
                EvaluateArrayKeywords(instance, schema, rootSchema, path, errors, depth);
                break;

            case JsonValueKind.Object:
                EvaluateObjectKeywords(instance, schema, rootSchema, path, errors, depth);
                break;
        }
    }

    /// <summary>
    /// Evaluates string-specific JSON Schema keywords (<c>minLength</c>, <c>maxLength</c>, <c>pattern</c>, <c>format</c>).
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="schema">The schema node.</param>
    /// <param name="path">The JSON path.</param>
    /// <param name="errors">The target error list.</param>
    private static void EvaluateStringKeywords(
        string value,
        JsonElement schema,
        string path,
        List<ManifestValidationError> errors)
    {
        if (schema.TryGetProperty("minLength", out var minLenEl) &&
            minLenEl.TryGetInt32(out var minLen) &&
            value.Length < minLen)
        {
            var code = minLen == 1 && value.Length == 0
                ? "MANIFEST_MISSING_REQUIRED_FIELD"
                : MapStringConstraintCode(path, isLimit: false);
            errors.Add(new ManifestValidationError(
                code,
                path,
                $"String at '{path}' must be at least {minLen} character(s) long."));
        }

        if (schema.TryGetProperty("maxLength", out var maxLenEl) &&
            maxLenEl.TryGetInt32(out var maxLen) &&
            value.Length > maxLen)
        {
            errors.Add(new ManifestValidationError(
                MapStringConstraintCode(path, isLimit: true),
                path,
                $"String at '{path}' exceeds maximum length of {maxLen} characters."));
        }

        if (schema.TryGetProperty("pattern", out var patternEl) && patternEl.ValueKind == JsonValueKind.String)
        {
            var pattern = patternEl.GetString()!;
            try
            {
                if (!Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, SchemaRegexTimeout))
                {
                    errors.Add(new ManifestValidationError(
                        MapPatternMismatchCode(path),
                        path,
                        $"Value at '{path}' does not match the required format pattern."));
                }
            }
            catch (RegexMatchTimeoutException)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    path,
                    $"Pattern validation timed out for '{path}'."));
            }
        }

        if (schema.TryGetProperty("format", out var formatEl) && formatEl.ValueKind == JsonValueKind.String)
        {
            var format = formatEl.GetString()!;
            if (!ValidateFormat(value, format))
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    path,
                    $"Value at '{path}' is not a valid '{format}'."));
            }
        }
    }

    /// <summary>
    /// Evaluates numeric JSON Schema keywords (<c>minimum</c>, <c>maximum</c>, <c>exclusiveMinimum</c>, <c>exclusiveMaximum</c>, <c>multipleOf</c>).
    /// </summary>
    /// <param name="instance">The JSON number element.</param>
    /// <param name="schema">The schema node.</param>
    /// <param name="path">The JSON path.</param>
    /// <param name="errors">The target error list.</param>
    private static void EvaluateNumberKeywords(
        JsonElement instance,
        JsonElement schema,
        string path,
        List<ManifestValidationError> errors)
    {
        if (!instance.TryGetDouble(out var value))
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                $"Numeric value at '{path}' is out of supported range."));
            return;
        }

        if (schema.TryGetProperty("minimum", out var minEl) && minEl.TryGetDouble(out var min) && value < min)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                $"Numeric value at '{path}' must be at least {min}."));
        }

        if (schema.TryGetProperty("maximum", out var maxEl) && maxEl.TryGetDouble(out var max) && value > max)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                $"Numeric value at '{path}' must not exceed {max}."));
        }

        if (schema.TryGetProperty("exclusiveMinimum", out var exMinEl) && exMinEl.TryGetDouble(out var exMin) && value <= exMin)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                $"Numeric value at '{path}' must be strictly greater than {exMin}."));
        }

        if (schema.TryGetProperty("exclusiveMaximum", out var exMaxEl) && exMaxEl.TryGetDouble(out var exMax) && value >= exMax)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_INVALID_CONSTRAINT",
                path,
                $"Numeric value at '{path}' must be strictly less than {exMax}."));
        }

        if (schema.TryGetProperty("multipleOf", out var multEl) && multEl.TryGetDouble(out var multipleOf) && multipleOf > 0)
        {
            var quotient = value / multipleOf;
            if (Math.Abs(quotient - Math.Round(quotient)) > 1e-9)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_INVALID_CONSTRAINT",
                    path,
                    $"Numeric value at '{path}' must be a multiple of {multipleOf}."));
            }
        }
    }

    /// <summary>
    /// Evaluates array JSON Schema keywords (<c>minItems</c>, <c>maxItems</c>, <c>uniqueItems</c>, <c>items</c>).
    /// </summary>
    /// <param name="instance">The JSON array element.</param>
    /// <param name="schema">The schema node.</param>
    /// <param name="rootSchema">The root schema document.</param>
    /// <param name="path">The JSON path.</param>
    /// <param name="errors">The target error list.</param>
    /// <param name="depth">Current recursion depth.</param>
    private static void EvaluateArrayKeywords(
        JsonElement instance,
        JsonElement schema,
        JsonElement rootSchema,
        string path,
        List<ManifestValidationError> errors,
        int depth)
    {
        var count = instance.GetArrayLength();

        if (schema.TryGetProperty("minItems", out var minItemsEl) &&
            minItemsEl.TryGetInt32(out var minItems) &&
            count < minItems)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_MISSING_REQUIRED_FIELD",
                path,
                $"Array at '{path}' must contain at least {minItems} item(s)."));
        }

        if (schema.TryGetProperty("maxItems", out var maxItemsEl) &&
            maxItemsEl.TryGetInt32(out var maxItems) &&
            count > maxItems)
        {
            errors.Add(new ManifestValidationError(
                "MANIFEST_LIMIT_EXCEEDED",
                path,
                $"Array at '{path}' exceeds maximum count of {maxItems} items."));
        }

        if (schema.TryGetProperty("uniqueItems", out var uniqueEl) &&
            uniqueEl.ValueKind == JsonValueKind.True)
        {
            var seen = new List<JsonElement>(count);
            var index = 0;
            foreach (var item in instance.EnumerateArray())
            {
                if (seen.Any(existing => JsonElementsEqual(existing, item)))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_INVALID_CONSTRAINT",
                        $"{path}[{index}]",
                        $"Array at '{path}' contains a duplicate item."));
                }
                else
                {
                    seen.Add(item);
                }

                index++;
            }
        }

        if (schema.TryGetProperty("items", out var itemSchema))
        {
            var index = 0;
            foreach (var item in instance.EnumerateArray())
            {
                EvaluateNode(item, itemSchema, rootSchema, $"{path}[{index}]", errors, depth + 1);
                index++;
            }
        }
    }

    /// <summary>
    /// Evaluates object JSON Schema keywords (<c>required</c>, <c>properties</c>, <c>additionalProperties</c>).
    /// </summary>
    /// <param name="instance">The JSON object element.</param>
    /// <param name="schema">The schema node.</param>
    /// <param name="rootSchema">The root schema document.</param>
    /// <param name="path">The JSON path.</param>
    /// <param name="errors">The target error list.</param>
    /// <param name="depth">Current recursion depth.</param>
    private static void EvaluateObjectKeywords(
        JsonElement instance,
        JsonElement schema,
        JsonElement rootSchema,
        string path,
        List<ManifestValidationError> errors,
        int depth)
    {
        if (schema.TryGetProperty("required", out var requiredEl) && requiredEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var req in requiredEl.EnumerateArray())
            {
                var propName = req.GetString()!;
                if (!instance.TryGetProperty(propName, out _))
                {
                    errors.Add(new ManifestValidationError(
                        "MANIFEST_MISSING_REQUIRED_FIELD",
                        $"{path}.{propName}",
                        $"Required field '{propName}' is missing at '{path}'."));
                }
            }
        }

        var hasProperties = schema.TryGetProperty("properties", out var propsSchema) &&
                            propsSchema.ValueKind == JsonValueKind.Object;
        var disallowAdditional = schema.TryGetProperty("additionalProperties", out var addPropsEl) &&
                                 addPropsEl.ValueKind == JsonValueKind.False;

        foreach (var prop in instance.EnumerateObject())
        {
            var propPath = $"{path}.{prop.Name}";
            if (hasProperties && propsSchema.TryGetProperty(prop.Name, out var childSchema))
            {
                EvaluateNode(prop.Value, childSchema, rootSchema, propPath, errors, depth + 1);
            }
            else if (disallowAdditional)
            {
                errors.Add(new ManifestValidationError(
                    "MANIFEST_UNKNOWN_FIELD",
                    propPath,
                    $"Unrecognized field '{prop.Name}' is prohibited at '{path}'."));
            }
        }
    }

    /// <summary>
    /// Resolves a local JSON Pointer reference starting with <c>#/</c>.
    /// </summary>
    /// <param name="rootSchema">The root schema element.</param>
    /// <param name="reference">The <c>$ref</c> string.</param>
    /// <param name="resolved">The resolved target schema element.</param>
    /// <returns><see langword="true"/> when resolution succeeded.</returns>
    private static bool TryResolveLocalRef(JsonElement rootSchema, string reference, out JsonElement resolved)
    {
        resolved = default;
        if (!reference.StartsWith("#/", StringComparison.Ordinal))
        {
            return false;
        }

        var segments = reference[2..].Split('/');
        var current = rootSchema;
        foreach (var rawSegment in segments)
        {
            var segment = rawSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
            {
                return false;
            }
        }

        resolved = current;
        return true;
    }

    /// <summary>
    /// Checks whether a JSON instance matches a JSON Schema <c>type</c> string or array of type names.
    /// </summary>
    /// <param name="instance">The JSON instance element.</param>
    /// <param name="typeSchema">The schema <c>type</c> element.</param>
    /// <returns><see langword="true"/> if the instance matches at least one declared type.</returns>
    private static bool MatchesType(JsonElement instance, JsonElement typeSchema)
    {
        if (typeSchema.ValueKind == JsonValueKind.String)
        {
            return MatchesSingleType(instance, typeSchema.GetString()!);
        }

        if (typeSchema.ValueKind == JsonValueKind.Array)
        {
            foreach (var candidate in typeSchema.EnumerateArray())
            {
                if (candidate.ValueKind == JsonValueKind.String && MatchesSingleType(instance, candidate.GetString()!))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Checks whether a JSON element matches a single JSON Schema primitive type keyword.
    /// </summary>
    /// <param name="instance">The JSON element.</param>
    /// <param name="schemaType">The JSON Schema type keyword.</param>
    /// <returns><see langword="true"/> when compatible.</returns>
    private static bool MatchesSingleType(JsonElement instance, string schemaType)
    {
        return schemaType switch
        {
            "object" => instance.ValueKind == JsonValueKind.Object,
            "array" => instance.ValueKind == JsonValueKind.Array,
            "string" => instance.ValueKind == JsonValueKind.String,
            "boolean" => instance.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "null" => instance.ValueKind == JsonValueKind.Null,
            "number" => instance.ValueKind == JsonValueKind.Number,
            "integer" => instance.ValueKind == JsonValueKind.Number && IsIntegerJsonNumber(instance),
            _ => false
        };
    }

    /// <summary>
    /// Determines whether a JSON number represents an exact integer value.
    /// </summary>
    /// <param name="element">The JSON number element.</param>
    /// <returns><see langword="true"/> if the number has no fractional part.</returns>
    private static bool IsIntegerJsonNumber(JsonElement element)
    {
        if (element.TryGetInt64(out _))
        {
            return true;
        }

        if (element.TryGetDecimal(out var dec))
        {
            return dec == Math.Truncate(dec);
        }

        return false;
    }

    /// <summary>
    /// Performs deep structural equality comparison between two JSON elements.
    /// </summary>
    /// <param name="left">The first element.</param>
    /// <param name="right">The second element.</param>
    /// <returns><see langword="true"/> if structurally equal.</returns>
    internal static bool JsonElementsEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        return left.ValueKind switch
        {
            JsonValueKind.String => string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal),
            JsonValueKind.Number => left.TryGetDecimal(out var l) && right.TryGetDecimal(out var r)
                ? l == r
                : left.GetDouble().Equals(right.GetDouble()),
            JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => true,
            JsonValueKind.Array => left.GetArrayLength() == right.GetArrayLength() &&
                                   left.EnumerateArray().Zip(right.EnumerateArray(), JsonElementsEqual).All(static eq => eq),
            JsonValueKind.Object => ObjectsEqual(left, right),
            _ => false
        };
    }

    /// <summary>
    /// Performs structural equality comparison between two JSON objects.
    /// </summary>
    /// <param name="left">The first JSON object.</param>
    /// <param name="right">The second JSON object.</param>
    /// <returns><see langword="true"/> if both objects have identical properties and values.</returns>
    private static bool ObjectsEqual(JsonElement left, JsonElement right)
    {
        var leftProps = left.EnumerateObject().ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        var rightProps = right.EnumerateObject().ToDictionary(static p => p.Name, static p => p.Value, StringComparer.Ordinal);
        if (leftProps.Count != rightProps.Count)
        {
            return false;
        }

        foreach (var (name, val) in leftProps)
        {
            if (!rightProps.TryGetValue(name, out var other) || !JsonElementsEqual(val, other))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Validates structured JSON Schema string format keywords supported by the public manifest contract.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="format">The format keyword.</param>
    /// <returns><see langword="true"/> if valid for the format.</returns>
    internal static bool ValidateFormat(string value, string format)
    {
        return format switch
        {
            "uri" => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                     (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)),
            "email" => MailAddress.TryCreate(value, out _),
            "uuid" => Guid.TryParse(value, out _),
            "date-time" => DateTimeOffset.TryParse(value, out _),
            "hostname" => Uri.CheckHostName(value) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6,
            _ => true
        };
    }

    /// <summary>
    /// Maps a JSON path to the canonical error code for a <c>const</c> mismatch.
    /// </summary>
    /// <param name="path">The JSON path.</param>
    /// <returns>The canonical error code.</returns>
    private static string MapConstMismatchCode(string path)
    {
        return path.EndsWith(".format", StringComparison.Ordinal)
            ? "MANIFEST_UNSUPPORTED_FORMAT"
            : "MANIFEST_INVALID_CONSTRAINT";
    }

    /// <summary>
    /// Maps a JSON path to the canonical error code for an <c>enum</c> mismatch.
    /// </summary>
    /// <param name="path">The JSON path.</param>
    /// <returns>The canonical error code.</returns>
    private static string MapEnumMismatchCode(string path)
    {
        if (path.EndsWith(".schemaVersion", StringComparison.Ordinal))
        {
            return "MANIFEST_UNSUPPORTED_SCHEMA_VERSION";
        }

        if (path.EndsWith(".integrationFamily", StringComparison.Ordinal))
        {
            return "MANIFEST_UNSUPPORTED_INTEGRATION_FAMILY";
        }

        if (path.Contains(".capabilities", StringComparison.Ordinal))
        {
            return "MANIFEST_PROHIBITED_CAPABILITY";
        }

        if (path.EndsWith(".type", StringComparison.Ordinal) &&
            (path.Contains(".inputs[", StringComparison.Ordinal) || path.Contains(".outputs[", StringComparison.Ordinal)))
        {
            return "MANIFEST_INVALID_PARAMETER_TYPE";
        }

        if (path.Contains(".supportedPlatforms", StringComparison.Ordinal) ||
            path.EndsWith(".runtime", StringComparison.Ordinal))
        {
            return "MANIFEST_INCOMPATIBLE_VERSION";
        }

        if (path.Contains(".package.", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_PACKAGE_BINDING";
        }

        return "MANIFEST_INVALID_CONSTRAINT";
    }

    /// <summary>
    /// Maps a JSON path to the canonical error code for a <c>pattern</c> mismatch.
    /// </summary>
    /// <param name="path">The JSON path.</param>
    /// <returns>The canonical error code.</returns>
    private static string MapPatternMismatchCode(string path)
    {
        if (path.EndsWith(".version", StringComparison.Ordinal) ||
            path.EndsWith("Version", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_VERSION";
        }

        if (path.EndsWith(".sha256", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_PACKAGE_BINDING";
        }

        if (path.EndsWith("Id", StringComparison.Ordinal) ||
            path.EndsWith(".id", StringComparison.Ordinal) ||
            path.EndsWith(".name", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_IDENTIFIER";
        }

        return "MANIFEST_INVALID_CONSTRAINT";
    }

    /// <summary>
    /// Maps a JSON path to the canonical error code for a string length violation.
    /// </summary>
    /// <param name="path">The JSON path.</param>
    /// <param name="isLimit">Whether the violation is an upper-bound limit.</param>
    /// <returns>The canonical error code.</returns>
    private static string MapStringConstraintCode(string path, bool isLimit)
    {
        if (path.EndsWith(".regex", StringComparison.Ordinal))
        {
            return "MANIFEST_UNSAFE_REGEX";
        }

        if (isLimit)
        {
            return "MANIFEST_LIMIT_EXCEEDED";
        }

        if (path.EndsWith("Id", StringComparison.Ordinal) || path.EndsWith(".id", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_IDENTIFIER";
        }

        return "MANIFEST_INVALID_CONSTRAINT";
    }

    /// <summary>
    /// Maps a JSON path to the canonical error code for a JSON type mismatch.
    /// </summary>
    /// <param name="path">The JSON path.</param>
    /// <returns>The canonical error code.</returns>
    private static string MapTypeMismatchCode(string path)
    {
        if (path.EndsWith(".type", StringComparison.Ordinal))
        {
            return "MANIFEST_INVALID_PARAMETER_TYPE";
        }

        return "MANIFEST_INVALID_CONSTRAINT";
    }
}
