using System.Text.Json;
using System.Text.RegularExpressions;
using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Validates custom action manifest JSON using the public manifest's embedded JSON Schema contract.</summary>
public static class CustomActionManifestValidator
{
    /// <summary>Validates a submitted document against the currently loaded public validation sub-manifest.</summary>
    public static ManifestValidationReport Validate(string rawJson, PublicManifestSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var diagnostics = new List<ManifestValidationDiagnostic>();
        if (snapshot.Manifest is not { } manifest || !snapshot.IsCompatible)
            return new ManifestValidationReport(false, null, [new("MANIFEST_VALIDATION_CONTRACT_UNAVAILABLE", "$", "Load a supported public manifest validation contract before validating custom manifests.")]);
        var validation = manifest.ManifestValidation;
        var schemaVersion = GetString(validation, "schemaVersion");
        var supported = validation.TryGetProperty("supportedSchemaVersions", out var versions) && versions.ValueKind == JsonValueKind.Array && versions.EnumerateArray().Any(item => item.GetString() == schemaVersion);
        if (!supported) return new ManifestValidationReport(false, schemaVersion, [new("MANIFEST_UNSUPPORTED_SCHEMA_VERSION", "$.schemaVersion", "The public validation contract has an unsupported schema version.")]);
        var maxBytes = validation.TryGetProperty("limits", out var limits) && limits.TryGetProperty("maxPayloadBytes", out var max) && max.TryGetInt32(out var number) ? number : 65_536;
        if (System.Text.Encoding.UTF8.GetByteCount(rawJson) > maxBytes)
            return new ManifestValidationReport(false, schemaVersion, [new("MANIFEST_PAYLOAD_TOO_LARGE", "$", $"Manifest exceeds the public limit of {maxBytes} bytes.")]);
        JsonDocument inputDocument;
        try { inputDocument = JsonDocument.Parse(rawJson, new JsonDocumentOptions { MaxDepth = 32 }); }
        catch (JsonException) { return new ManifestValidationReport(false, schemaVersion, [new("MANIFEST_INVALID_JSON", "$", "Manifest must be valid JSON with a maximum depth of 32.")]); }
        using (inputDocument)
        {
            if (!validation.TryGetProperty("customActionManifestSchema", out var schema) || schema.ValueKind != JsonValueKind.Object)
                return new ManifestValidationReport(false, schemaVersion, [new("MANIFEST_VALIDATION_SCHEMA_MISSING", "$", "The public validation sub-manifest does not contain a usable JSON Schema.")]);
            ValidateNode(inputDocument.RootElement, schema, schema, "$", diagnostics, 0);
        }
        return new ManifestValidationReport(diagnostics.Count == 0, schemaVersion, diagnostics);
    }

    /// <summary>Evaluates the supported JSON Schema keywords recursively with bounded depth and safe patterns.</summary>
    private static void ValidateNode(JsonElement value, JsonElement schema, JsonElement rootSchema, string path, ICollection<ManifestValidationDiagnostic> errors, int depth)
    {
        if (depth > 32) { errors.Add(new("MANIFEST_LIMIT_EXCEEDED", path, "Manifest schema nesting exceeds 32 levels.")); return; }
        if (schema.TryGetProperty("$ref", out var reference) && reference.GetString() is { } refText && refText.StartsWith("#/$defs/", StringComparison.Ordinal))
        {
            var name = refText[8..];
            if (rootSchema.TryGetProperty("$defs", out var defs) && defs.TryGetProperty(name, out var resolved)) ValidateNode(value, resolved, rootSchema, path, errors, depth + 1);
            else errors.Add(new("MANIFEST_SCHEMA_REFERENCE_INVALID", path, "The public schema contains an unresolved local reference."));
        }
        if (schema.TryGetProperty("type", out var typeSchema) && !MatchesType(value, typeSchema)) Add(errors, "MANIFEST_INVALID_TYPE", path, "Value has a type not allowed by the public manifest schema.");
        if (schema.TryGetProperty("const", out var constant) && !JsonEqual(value, constant)) Add(errors, "MANIFEST_INVALID_VALUE", path, "Value does not match the required constant.");
        if (schema.TryGetProperty("enum", out var enumeration) && !enumeration.EnumerateArray().Any(item => JsonEqual(value, item))) Add(errors, "MANIFEST_INVALID_VALUE", path, "Value is not one of the declared values.");
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required)) foreach (var item in required.EnumerateArray())
                if (!value.TryGetProperty(item.GetString()!, out _)) Add(errors, "MANIFEST_REQUIRED_FIELD_MISSING", path + "." + item.GetString(), "Required field is missing.");
            var known = new HashSet<string>(StringComparer.Ordinal);
            if (schema.TryGetProperty("properties", out var properties))
                foreach (var property in properties.EnumerateObject())
                {
                    known.Add(property.Name);
                    if (value.TryGetProperty(property.Name, out var child)) ValidateNode(child, property.Value, rootSchema, path + "." + property.Name, errors, depth + 1);
                }
            if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.False)
                foreach (var property in value.EnumerateObject()) if (!known.Contains(property.Name)) Add(errors, "MANIFEST_UNKNOWN_FIELD", path + "." + property.Name, "Unknown fields are not allowed by the public schema.");
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            CheckBound(schema, "minItems", value.GetArrayLength(), path, errors, "MANIFEST_LIMIT_EXCEEDED");
            CheckBound(schema, "maxItems", value.GetArrayLength(), path, errors, "MANIFEST_LIMIT_EXCEEDED");
            if (schema.TryGetProperty("uniqueItems", out var unique) && unique.ValueKind == JsonValueKind.True)
            {
                var elements = value.EnumerateArray().ToArray();
                for (var i = 0; i < elements.Length; i++) for (var j = i + 1; j < elements.Length; j++) if (JsonEqual(elements[i], elements[j])) Add(errors, "MANIFEST_DUPLICATE_VALUE", path, "Array items must be unique.");
            }
            if (schema.TryGetProperty("items", out var itemSchema)) { var index = 0; foreach (var item in value.EnumerateArray()) ValidateNode(item, itemSchema, rootSchema, $"{path}[{index++}]", errors, depth + 1); }
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString() ?? string.Empty;
            CheckBound(schema, "minLength", text.Length, path, errors, "MANIFEST_LIMIT_EXCEEDED");
            CheckBound(schema, "maxLength", text.Length, path, errors, "MANIFEST_LIMIT_EXCEEDED");
            if (schema.TryGetProperty("pattern", out var pattern))
            {
                try { if (!Regex.IsMatch(text, pattern.GetString()!, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100))) Add(errors, "MANIFEST_INVALID_IDENTIFIER", path, "Value does not match the public schema pattern."); }
                catch (ArgumentException) { Add(errors, "MANIFEST_UNSAFE_REGEX", path, "The public schema pattern is unsupported by the safe regex engine."); }
            }
            if (schema.TryGetProperty("format", out var format) && format.GetString() == "uri" && !Uri.TryCreate(text, UriKind.Absolute, out _)) Add(errors, "MANIFEST_INVALID_VALUE", path, "Value must be an absolute URI.");
        }
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var numeric))
        {
            CheckNumber(schema, "minimum", numeric, path, errors, static (a, b) => a >= b);
            CheckNumber(schema, "maximum", numeric, path, errors, static (a, b) => a <= b);
            CheckNumber(schema, "exclusiveMinimum", numeric, path, errors, static (a, b) => a > b);
            CheckNumber(schema, "exclusiveMaximum", numeric, path, errors, static (a, b) => a < b);
            CheckNumber(schema, "multipleOf", numeric, path, errors, static (a, b) => b > 0 && Math.Abs(a / b - Math.Round(a / b)) < 1e-9);
        }
    }

    /// <summary>Checks JSON Schema type membership, including union types.</summary>
    private static bool MatchesType(JsonElement value, JsonElement type) => type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Any(item => MatchesType(value, item)) : type.GetString() switch
    {
        "object" => value.ValueKind == JsonValueKind.Object, "array" => value.ValueKind == JsonValueKind.Array, "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False, "null" => value.ValueKind == JsonValueKind.Null,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var n) && Math.Truncate(n) == n,
        "number" => value.ValueKind == JsonValueKind.Number, _ => true
    };
    /// <summary>Checks a numeric schema bound when declared.</summary>
    private static void CheckNumber(JsonElement schema, string key, double value, string path, ICollection<ManifestValidationDiagnostic> errors, Func<double, double, bool> predicate)
    { if (schema.TryGetProperty(key, out var bound) && bound.TryGetDouble(out var expected) && !predicate(value, expected)) Add(errors, "MANIFEST_INVALID_CONSTRAINT", path, $"Value violates the {key} constraint."); }
    /// <summary>Checks an integer item or string length bound when declared.</summary>
    private static void CheckBound(JsonElement schema, string key, int value, string path, ICollection<ManifestValidationDiagnostic> errors, string code)
    { if (schema.TryGetProperty(key, out var bound) && bound.TryGetInt32(out var expected) && (key.StartsWith("min", StringComparison.Ordinal) ? value < expected : value > expected)) Add(errors, code, path, $"Value violates the {key} limit."); }
    /// <summary>Compares JSON values structurally.</summary>
    private static bool JsonEqual(JsonElement left, JsonElement right) => left.ValueKind == right.ValueKind && left.GetRawText() == right.GetRawText() || left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number && left.GetDouble() == right.GetDouble();
    /// <summary>Reads a string property safely.</summary>
    private static string GetString(JsonElement value, string name) => value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() ?? string.Empty : string.Empty;
    /// <summary>Adds a structured validation diagnostic.</summary>
    private static void Add(ICollection<ManifestValidationDiagnostic> errors, string code, string field, string message) => errors.Add(new(code, field, message));
}
