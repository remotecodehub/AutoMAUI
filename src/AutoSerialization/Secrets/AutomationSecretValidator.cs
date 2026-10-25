using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization.Secrets;

/// <summary>
/// Validates secret declarations against format, syntax, uniqueness, and security rules (Issue #5).
/// Enforces PKG080, PKG081, PKG082, and SEC004 without accessing external providers or loading secrets.
/// </summary>
public sealed class AutomationSecretValidator
{
    private static readonly Regex IdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> DisallowedSecretFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "value", "secretValue", "password", "token", "apiKey", "credential", "secret"
    };

    /// <summary>
    /// Validates a list of secret declarations.
    /// </summary>
    public PackageValidationResult Validate(IEnumerable<AutomationSecretDeclaration>? secrets, string? sourcePath = null)
    {
        var result = new PackageValidationResult();

        if (secrets == null)
        {
            return result;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var s in secrets)
        {
            // 1. Name syntax check
            if (string.IsNullOrWhiteSpace(s.Name) || !IdentifierRegex.IsMatch(s.Name))
            {
                result.AddError(
                    SecretDiagnosticCodes.InvalidSecretDeclaration,
                    $"Secret name '{s.Name}' is invalid. Secret names must be valid identifiers (alphanumeric starting with letter or underscore).",
                    s.Name);
                continue;
            }

            // 2. Uniqueness check
            if (!seen.Add(s.Name))
            {
                result.AddError(
                    SecretDiagnosticCodes.DuplicateSecretDeclaration,
                    $"Duplicate secret declaration '{s.Name}'. Secret names must be unique within an automation manifest.",
                    s.Name);
            }

            // 3. Reference syntax check
            if (!string.IsNullOrEmpty(s.Reference) && !SecretReference.IsValidReference(s.Reference))
            {
                result.AddError(
                    SecretDiagnosticCodes.InvalidSecretReference,
                    $"Secret reference '{s.Reference}' for secret '{s.Name}' contains invalid characters or traversal sequences.",
                    s.Name);
            }
        }

        return result;
    }

    /// <summary>
    /// Checks whether a property name is forbidden in secret declarations because it represents a raw credential or value.
    /// </summary>
    public static bool IsDisallowedSecretPropertyName(string propertyName)
    {
        return !string.IsNullOrWhiteSpace(propertyName) && DisallowedSecretFieldNames.Contains(propertyName.Trim());
    }
}
