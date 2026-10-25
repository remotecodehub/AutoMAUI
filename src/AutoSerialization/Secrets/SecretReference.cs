using System.Text.RegularExpressions;
using AutoCore;

namespace AutoSerialization.Secrets;

/// <summary>
/// Represents a provider-independent reference to a secret required by an automation.
/// Never holds or serializes secret values.
/// </summary>
public sealed record SecretReference
{
    private static readonly Regex ValidIdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Logical name of the secret as declared in the automation manifest (e.g. "ErpApiKey").
    /// </summary>
    public string LogicalName { get; init; }

    /// <summary>
    /// Raw declared reference string from manifest, if provided (e.g. "vault/erp/api-key").
    /// </summary>
    public string? RawReference { get; init; }

    /// <summary>
    /// Optional provider hint extracted from reference prefix or scheme (e.g. "vault").
    /// If null, the runtime default provider is used.
    /// </summary>
    public string? ProviderHint { get; init; }

    /// <summary>
    /// Provider-independent path or secret identifier (e.g. "erp/api-key" or "database/credentials").
    /// </summary>
    public string Path { get; init; }

    /// <summary>
    /// Optional specific field or key within the secret payload (e.g. "api-key").
    /// </summary>
    public string? Key { get; init; }

    /// <summary>
    /// Whether the secret must be successfully resolved for execution to continue.
    /// </summary>
    public bool Required { get; init; } = true;

    /// <summary>
    /// Optional human-readable description of what this secret is used for.
    /// </summary>
    public string? Description { get; init; }

    public SecretReference(
        string logicalName,
        string path,
        string? key = null,
        string? providerHint = null,
        string? rawReference = null,
        bool required = true,
        string? description = null)
    {
        if (string.IsNullOrWhiteSpace(logicalName))
        {
            throw new ArgumentException("Secret logical name must not be empty.", nameof(logicalName));
        }

        LogicalName = logicalName.Trim();
        Path = (path ?? string.Empty).Trim().TrimStart('/');
        Key = string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        ProviderHint = string.IsNullOrWhiteSpace(providerHint) ? null : providerHint.Trim().ToLowerInvariant();
        RawReference = rawReference;
        Required = required;
        Description = description;
    }

    /// <summary>
    /// Parses a declared secret into a normalized <see cref="SecretReference"/>.
    /// Supports:
    /// - Scheme format: "vault://secret/path#key" or "vault://path"
    /// - Fragment format: "vault/path#key" or "path#key"
    /// - Slash prefix format: "vault/path/to/secret"
    /// - Plain path: "path/to/secret"
    /// - Null/empty reference: defaults to LogicalName as Path
    /// </summary>
    public static SecretReference Parse(
        string logicalName,
        string? rawReference = null,
        bool required = true,
        string? description = null)
    {
        if (string.IsNullOrWhiteSpace(logicalName))
        {
            throw new ArgumentException("Secret logical name cannot be null or whitespace.", nameof(logicalName));
        }

        string trimmedName = logicalName.Trim();

        if (string.IsNullOrWhiteSpace(rawReference))
        {
            return new SecretReference(
                logicalName: trimmedName,
                path: trimmedName,
                key: null,
                providerHint: null,
                rawReference: rawReference,
                required: required,
                description: description);
        }

        string refStr = rawReference.Trim();

        // 1. Check URI scheme format, e.g. "vault://path/to/secret#key"
        int schemeIdx = refStr.IndexOf("://", StringComparison.Ordinal);
        if (schemeIdx > 0)
        {
            string scheme = refStr[..schemeIdx];
            string remainder = refStr[(schemeIdx + 3)..];

            string? key = null;
            int hashIdx = remainder.IndexOf('#');
            if (hashIdx >= 0)
            {
                key = remainder[(hashIdx + 1)..];
                remainder = remainder[..hashIdx];
            }

            return new SecretReference(
                logicalName: trimmedName,
                path: remainder.TrimStart('/'),
                key: key,
                providerHint: scheme,
                rawReference: rawReference,
                required: required,
                description: description);
        }

        // 2. Check fragment format, e.g. "vault/path#key" or "path#key"
        int fragmentIdx = refStr.IndexOf('#');
        if (fragmentIdx >= 0)
        {
            string pathPart = refStr[..fragmentIdx];
            string keyPart = refStr[(fragmentIdx + 1)..];

            string? provider = null;
            if (pathPart.StartsWith("vault/", StringComparison.OrdinalIgnoreCase))
            {
                provider = "vault";
                pathPart = pathPart[6..];
            }

            return new SecretReference(
                logicalName: trimmedName,
                path: pathPart.TrimStart('/'),
                key: keyPart,
                providerHint: provider,
                rawReference: rawReference,
                required: required,
                description: description);
        }

        // 3. Check prefix format "vault/..."
        if (refStr.StartsWith("vault/", StringComparison.OrdinalIgnoreCase))
        {
            string pathPart = refStr[6..].TrimStart('/');
            return new SecretReference(
                logicalName: trimmedName,
                path: pathPart,
                key: null,
                providerHint: "vault",
                rawReference: rawReference,
                required: required,
                description: description);
        }

        // 4. Default to raw reference as path
        return new SecretReference(
            logicalName: trimmedName,
            path: refStr.TrimStart('/'),
            key: null,
            providerHint: null,
            rawReference: rawReference,
            required: required,
            description: description);
    }

    /// <summary>
    /// Creates a <see cref="SecretReference"/> from an <see cref="AutomationSecretDeclaration"/>.
    /// </summary>
    public static SecretReference FromDeclaration(AutomationSecretDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        return Parse(declaration.Name, declaration.Reference, declaration.Required, declaration.Description);
    }

    /// <summary>
    /// Validates whether a reference path or raw reference contains invalid or dangerous characters.
    /// </summary>
    public static bool IsValidReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return true; // Empty reference defaults to LogicalName
        }

        // Must not contain backslashes, directory traversal "..", null bytes, control characters
        if (reference.Contains('\\') ||
            reference.Contains("..") ||
            reference.Contains('\0') ||
            reference.Any(char.IsControl))
        {
            return false;
        }

        return true;
    }
}
