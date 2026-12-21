using AutoMAUI.Client.Core.Api.Contracts;
using System.Text.RegularExpressions;

namespace AutoMAUI.Client.Core.Services;

/// <summary>Validates authored parameters against the Server-provided action input declarations.</summary>
public static class WorkflowParameterValidation
{
    /// <summary>Returns actionable diagnostics for unknown, duplicated, missing, and disallowed parameters.</summary>
    public static IReadOnlyList<string> Validate(WorkflowAuthoringActionMetadata action, IEnumerable<WorkflowParameterEditorModel> parameters)
    {
        ArgumentNullException.ThrowIfNull(action);
        var entries = parameters.ToArray();
        var issues = new List<string>();
        var declaredEntries = entries.Where(static parameter => parameter.Key is not ("manifestId" or "manifestVersion")).ToArray();
        foreach (var duplicate in declaredEntries.Where(static p => !string.IsNullOrWhiteSpace(p.Key)).GroupBy(static p => p.Key, StringComparer.Ordinal).Where(static g => g.Count() > 1))
            issues.Add($"Parameter '{duplicate.Key}' is duplicated.");
        foreach (var parameter in declaredEntries)
        {
            var declaration = action.Inputs.FirstOrDefault(input => string.Equals(input.Name, parameter.Key, StringComparison.Ordinal));
            if (declaration is null) { issues.Add($"Parameter '{parameter.Key}' is not declared by action '{action.ActivityType}'."); continue; }
            if (declaration.Required && string.IsNullOrWhiteSpace(parameter.Value)) issues.Add($"Parameter '{declaration.Name}' is required.");
            if (declaration.AllowedValuesJson.Count > 0 && !string.IsNullOrWhiteSpace(parameter.Value) &&
                !declaration.AllowedValuesJson.Any(value => string.Equals(JsonScalar(value), parameter.Value, StringComparison.Ordinal)))
                issues.Add($"Parameter '{declaration.Name}' must match one of its declared allowed values.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "integer" && !long.TryParse(parameter.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _))
                issues.Add($"Parameter '{declaration.Name}' must be an integer.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "number" && (!double.TryParse(parameter.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsedNumber) || double.IsNaN(parsedNumber) || double.IsInfinity(parsedNumber)))
                issues.Add($"Parameter '{declaration.Name}' must be a number.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "uri" && (!Uri.TryCreate(parameter.Value, UriKind.Absolute, out var parameterUri) || parameterUri.Scheme is not ("http" or "https")))
                issues.Add($"Parameter '{declaration.Name}' must be an absolute HTTP or HTTPS URI.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "boolean" && !bool.TryParse(parameter.Value, out _))
                issues.Add($"Parameter '{declaration.Name}' must be true or false.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "array" && !HasJsonKind(parameter.Value, System.Text.Json.JsonValueKind.Array)) issues.Add($"Parameter '{declaration.Name}' must be a JSON array.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "object" && !HasJsonKind(parameter.Value, System.Text.Json.JsonValueKind.Object)) issues.Add($"Parameter '{declaration.Name}' must be a JSON object.");
            if (!string.IsNullOrWhiteSpace(parameter.Value) && declaration.Type == "duration" && !IsDuration(parameter.Value)) issues.Add($"Parameter '{declaration.Name}' must be an ISO-8601 or TimeSpan duration.");
            ValidateConstraints(declaration, parameter.Value, issues);
        }
        foreach (var required in action.Inputs.Where(static input => input.Required))
            if (!declaredEntries.Any(parameter => parameter.Key == required.Name) && string.IsNullOrWhiteSpace(required.DefaultValueJson)) issues.Add($"Parameter '{required.Name}' is required.");
        return issues;
    }

    /// <summary>Validates numeric and string metadata constraints using a bounded non-backtracking regex engine.</summary>
    private static void ValidateConstraints(WorkflowAuthoringParameterMetadata input, string value, ICollection<string> issues)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        if (input.NumericConstraints is { } numeric && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            if (numeric.Minimum is { } minimum && number < minimum) issues.Add($"Parameter '{input.Name}' must be at least {minimum}.");
            if (numeric.Maximum is { } maximum && number > maximum) issues.Add($"Parameter '{input.Name}' must be at most {maximum}.");
            if (numeric.ExclusiveMinimum is { } exclusiveMinimum && number <= exclusiveMinimum) issues.Add($"Parameter '{input.Name}' must be greater than {exclusiveMinimum}.");
            if (numeric.ExclusiveMaximum is { } exclusiveMaximum && number >= exclusiveMaximum) issues.Add($"Parameter '{input.Name}' must be less than {exclusiveMaximum}.");
            if (numeric.MultipleOf is { } multipleOf && multipleOf > 0 && Math.Abs(number / multipleOf - Math.Round(number / multipleOf)) > 1e-9) issues.Add($"Parameter '{input.Name}' must be a multiple of {multipleOf}.");
        }
        if (input.StringConstraints is not { } text) return;
        if (text.MinLength is { } minLength && value.Length < minLength) issues.Add($"Parameter '{input.Name}' must be at least {minLength} characters.");
        if (text.MaxLength is { } maxLength && value.Length > maxLength) issues.Add($"Parameter '{input.Name}' must not exceed {maxLength} characters.");
        if (text.Prefix is { } prefix && !value.StartsWith(prefix, StringComparison.Ordinal)) issues.Add($"Parameter '{input.Name}' must start with '{prefix}'.");
        if (text.Suffix is { } suffix && !value.EndsWith(suffix, StringComparison.Ordinal)) issues.Add($"Parameter '{input.Name}' must end with '{suffix}'.");
        if (text.Format is "uri" && (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))) issues.Add($"Parameter '{input.Name}' must be an HTTP or HTTPS URI.");
        if (text.Format is "email" && !System.Net.Mail.MailAddress.TryCreate(value, out _)) issues.Add($"Parameter '{input.Name}' must be a valid email address.");
        if (text.Format is "uuid" && !Guid.TryParse(value, out _)) issues.Add($"Parameter '{input.Name}' must be a valid UUID.");
        if (text.Format is "date-time" && !DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out _)) issues.Add($"Parameter '{input.Name}' must be a valid date and time.");
        if (text.Format is "hostname" && (value.Length > 253 || value.Split('.').Any(static label => label.Length is < 1 or > 63))) issues.Add($"Parameter '{input.Name}' must be a valid hostname.");
        if (text.Regex is { } regex)
        {
            try { if (!Regex.IsMatch(value, regex, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(100))) issues.Add($"Parameter '{input.Name}' does not match the declared pattern."); }
            catch (ArgumentException) { issues.Add($"Parameter '{input.Name}' has an unsupported pattern constraint."); }
        }
    }

    /// <summary>Parses one bounded structured value and checks its JSON root kind.</summary>
    private static bool HasJsonKind(string value, System.Text.Json.JsonValueKind expected)
    {
        try { using var document = System.Text.Json.JsonDocument.Parse(value, new System.Text.Json.JsonDocumentOptions { MaxDepth = 16 }); return document.RootElement.ValueKind == expected; }
        catch (System.Text.Json.JsonException) { return false; }
    }
    /// <summary>Validates ISO-8601 or invariant TimeSpan duration text.</summary>
    private static bool IsDuration(string value)
    {
        if (TimeSpan.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out _)) return true;
        try { _ = System.Xml.XmlConvert.ToTimeSpan(value); return true; }
        catch (FormatException) { return false; }
    }

    /// <summary>Normalizes a JSON enum scalar to the string representation used by Elsa workflow parameters.</summary>
    private static string JsonScalar(string value)
    {
        try { using var document = System.Text.Json.JsonDocument.Parse(value); var item = document.RootElement; return item.ValueKind == System.Text.Json.JsonValueKind.String ? item.GetString() ?? string.Empty : item.ToString(); }
        catch (System.Text.Json.JsonException) { return value; }
    }
}
