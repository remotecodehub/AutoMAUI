using System.Collections;
using System.Globalization;
using System.Text.Json;
using AutoCore;

namespace AutoSerialization;

/// <summary>
/// Provides isolated, testable access to external environment variables (Issue #4).
/// Distinct from secret providers (Issue #5).
/// </summary>
public interface IEnvironmentVariableProvider
{
    /// <summary>
    /// Attempts to retrieve the value of an environment variable by name.
    /// </summary>
    bool TryGetEnvironmentVariable(string name, out string? value);

    /// <summary>
    /// Returns a read-only snapshot of all environment variables available in this provider.
    /// </summary>
    IReadOnlyDictionary<string, string?> GetAll();
}

/// <summary>
/// An isolated environment variable provider that never accesses the host machine and always returns empty.
/// </summary>
public sealed class NullEnvironmentVariableProvider : IEnvironmentVariableProvider
{
    public static readonly NullEnvironmentVariableProvider Instance = new();

    private static readonly IReadOnlyDictionary<string, string?> Empty =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

    public bool TryGetEnvironmentVariable(string name, out string? value)
    {
        value = null;
        return false;
    }

    public IReadOnlyDictionary<string, string?> GetAll() => Empty;
}

/// <summary>
/// Deterministic in-memory environment variable provider for unit testing and isolated evaluation.
/// Never reads from ambient host environment variables.
/// </summary>
public sealed class DictionaryEnvironmentVariableProvider : IEnvironmentVariableProvider
{
    private readonly Dictionary<string, string?> _variables;

    public DictionaryEnvironmentVariableProvider(
        IEnumerable<KeyValuePair<string, string?>>? variables = null,
        StringComparer? comparer = null)
    {
        _variables = new Dictionary<string, string?>(comparer ?? StringComparer.OrdinalIgnoreCase);
        if (variables != null)
        {
            foreach (var kvp in variables)
            {
                if (!string.IsNullOrWhiteSpace(kvp.Key))
                {
                    _variables[kvp.Key] = kvp.Value;
                }
            }
        }
    }

    public void Set(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _variables[name] = value;
    }

    public bool TryGetEnvironmentVariable(string name, out string? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            value = null;
            return false;
        }

        if (_variables.TryGetValue(name, out value))
        {
            return value is not null;
        }

        value = null;
        return false;
    }

    public IReadOnlyDictionary<string, string?> GetAll() =>
        new Dictionary<string, string?>(_variables, _variables.Comparer);
}

/// <summary>
/// Adapter over <see cref="Environment.GetEnvironmentVariable(string)"/> for host runtime execution.
/// Not used by default in unit tests or static validation.
/// </summary>
public sealed class SystemEnvironmentVariableProvider : IEnvironmentVariableProvider
{
    public static readonly SystemEnvironmentVariableProvider Instance = new();

    public bool TryGetEnvironmentVariable(string name, out string? value)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            value = null;
            return false;
        }

        value = Environment.GetEnvironmentVariable(name);
        return value is not null;
    }

    public IReadOnlyDictionary<string, string?> GetAll()
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && !string.IsNullOrWhiteSpace(key))
            {
                result[key] = entry.Value as string;
            }
        }

        return result;
    }
}

/// <summary>
/// Converts and validates textual environment variable values against canonical <see cref="AutomationTypeDescriptor"/> contracts
/// while redacting raw external values from all diagnostic messages (Issue #4).
/// </summary>
public static class EnvironmentValueConverter
{
    /// <summary>
    /// Converts a raw textual environment variable value to the specified <paramref name="targetType"/>.
    /// Never exposes <paramref name="rawText"/> in diagnostic messages.
    /// </summary>
    public static bool TryConvertStringValue(
        string environmentVariableName,
        string? rawText,
        AutomationTypeDescriptor targetType,
        out object? convertedValue,
        out PackageDiagnostic? diagnostic,
        bool isRequired = false,
        string? rawDeclaredType = null,
        string? targetPath = null)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        convertedValue = null;
        diagnostic = null;
        string path = targetPath ?? environmentVariableName;

        if (rawText is null)
        {
            if (isRequired)
            {
                diagnostic = new PackageDiagnostic(
                    VariableDiagnosticCodes.MissingRequiredEnvironmentVariable,
                    $"Required environment variable '{environmentVariableName}' is not set and has no fallback default value.",
                    DiagnosticSeverity.Error,
                    path);
                return false;
            }

            if (targetType.IsNullable)
            {
                convertedValue = null;
                return true;
            }

            convertedValue = VariableTypeHelper.GetCanonicalDefaultValue(targetType);
            return true;
        }

        // Handle empty or whitespace strings
        if (string.IsNullOrWhiteSpace(rawText))
        {
            if (targetType.Kind == AutomationTypeKind.Primitive &&
                targetType.TypeId == AutomationTypeIdentifiers.String)
            {
                // Special check if declared as "guid"
                if (!string.IsNullOrWhiteSpace(rawDeclaredType) &&
                    string.Equals(rawDeclaredType.Trim().TrimEnd('?'), "guid", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostic = new PackageDiagnostic(
                        VariableDiagnosticCodes.EnvironmentValueConversionFailed,
                        $"Environment variable '{environmentVariableName}' is empty or whitespace and cannot be converted to type '{rawDeclaredType}'.",
                        DiagnosticSeverity.Error,
                        path);
                    return false;
                }

                if (isRequired && rawText.Length == 0)
                {
                    diagnostic = new PackageDiagnostic(
                        VariableDiagnosticCodes.MissingRequiredEnvironmentVariable,
                        $"Required environment variable '{environmentVariableName}' cannot have an empty value.",
                        DiagnosticSeverity.Error,
                        path);
                    return false;
                }

                convertedValue = rawText;
                return true;
            }

            // For non-string types, an empty or whitespace string cannot be converted (unless nullable and empty string is rejected)
            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.EnvironmentValueConversionFailed,
                $"Environment variable '{environmentVariableName}' has an empty or whitespace value and cannot be converted to type '{targetType.ToCanonicalString()}'.",
                DiagnosticSeverity.Error,
                path);
            return false;
        }

        string trimmed = rawText.Trim();

        // Check legacy "guid" alias
        if (!string.IsNullOrWhiteSpace(rawDeclaredType) &&
            string.Equals(rawDeclaredType.Trim().TrimEnd('?'), "guid", StringComparison.OrdinalIgnoreCase))
        {
            if (Guid.TryParse(trimmed, out var guid))
            {
                convertedValue = guid.ToString("D", CultureInfo.InvariantCulture);
                return true;
            }

            diagnostic = new PackageDiagnostic(
                VariableDiagnosticCodes.EnvironmentValueConversionFailed,
                $"Environment variable '{environmentVariableName}' could not be converted to declared type '{rawDeclaredType}'.",
                DiagnosticSeverity.Error,
                path);
            return false;
        }

        if (targetType.Kind == AutomationTypeKind.Primitive)
        {
            switch (targetType.TypeId)
            {
                case AutomationTypeIdentifiers.String:
                    convertedValue = rawText;
                    return true;

                case AutomationTypeIdentifiers.Integer:
                    if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intVal))
                    {
                        convertedValue = intVal;
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.Long:
                    if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
                    {
                        convertedValue = longVal;
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.Double:
                    if (double.TryParse(trimmed, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double doubleVal) &&
                        double.IsFinite(doubleVal))
                    {
                        convertedValue = doubleVal;
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.Boolean:
                    if (bool.TryParse(trimmed, out bool boolVal))
                    {
                        convertedValue = boolVal;
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.DateTime:
                    if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset dtoVal))
                    {
                        convertedValue = dtoVal;
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.Binary:
                    Span<byte> buffer = new byte[((trimmed.Length * 3) + 3) / 4];
                    if (Convert.TryFromBase64String(trimmed, buffer, out int bytesWritten))
                    {
                        convertedValue = buffer[..bytesWritten].ToArray();
                        return true;
                    }
                    break;

                case AutomationTypeIdentifiers.Object:
                    if (TryParseJsonAny(trimmed, out var objVal))
                    {
                        convertedValue = objVal;
                        return true;
                    }
                    // For generic 'object' (unless declared as 'json'), fall back to raw string if not JSON
                    if (!string.Equals(rawDeclaredType?.Trim().TrimEnd('?'), "json", StringComparison.OrdinalIgnoreCase))
                    {
                        convertedValue = rawText;
                        return true;
                    }
                    break;
            }
        }
        else
        {
            switch (targetType.Kind)
            {
                case AutomationTypeKind.Collection:
                    if (TryParseJsonCollection(trimmed, targetType, out var collectionVal, out var colErr))
                    {
                        convertedValue = collectionVal;
                        return true;
                    }
                    if (!string.IsNullOrWhiteSpace(colErr))
                    {
                        diagnostic = new PackageDiagnostic(
                            VariableDiagnosticCodes.EnvironmentValueConversionFailed,
                            $"Environment variable '{environmentVariableName}' could not be converted to declared type '{targetType.ToCanonicalString()}': {colErr}",
                            DiagnosticSeverity.Error,
                            path);
                        return false;
                    }
                    break;

                case AutomationTypeKind.Structured:
                    if (TryParseJsonObject(trimmed, out var structuredVal))
                    {
                        convertedValue = structuredVal;
                        return true;
                    }
                    break;
            }
        }

        diagnostic = new PackageDiagnostic(
            VariableDiagnosticCodes.EnvironmentValueConversionFailed,
            $"Environment variable '{environmentVariableName}' could not be converted to declared type '{targetType.ToCanonicalString()}'.",
            DiagnosticSeverity.Error,
            path);
        return false;
    }

    private static bool TryParseJsonCollection(string json, AutomationTypeDescriptor collectionType, out object? result, out string? failureReason)
    {
        result = null;
        failureReason = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                failureReason = "Root JSON token is not an array.";
                return false;
            }

            object? unwrapped = VariableTypeHelper.UnwrapJsonElement(doc.RootElement);
            return VariableTypeHelper.TryValidateAndNormalizeValue(unwrapped, collectionType, out result, out failureReason);
        }
        catch (JsonException ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    private static bool TryParseJsonObject(string json, out object? result)
    {
        result = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            result = VariableTypeHelper.UnwrapJsonElement(doc.RootElement);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryParseJsonAny(string json, out object? result)
    {
        result = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            result = VariableTypeHelper.UnwrapJsonElement(doc.RootElement);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
