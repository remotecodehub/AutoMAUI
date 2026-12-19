using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Configuration;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Resolves externalized secret references (for example, <c>env:RUNPOD_API_KEY_ALT</c> or <c>RUNPOD_API_KEY</c>)
/// from the runtime configuration and process environment without storing raw secrets in persistence.
/// </summary>
/// <param name="configuration">Application configuration root.</param>
internal sealed partial class EnvironmentSecretReferenceResolver(IConfiguration configuration) : ISecretReferenceResolver
{
    /// <summary>
    /// Allowed secret reference name pattern (environment variable / configuration key format).
    /// </summary>
    [GeneratedRegex(@"^(?:env:)?[A-Za-z][A-Za-z0-9_:.-]{1,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedReferencePattern();

    /// <summary>
    /// Resolves the secret value for a validated external reference, or returns <see langword="null"/> if absent.
    /// </summary>
    public string? Resolve(string? secretReference)
    {
        if (string.IsNullOrWhiteSpace(secretReference))
        {
            return null;
        }

        var trimmed = secretReference.Trim();
        if (!AllowedReferencePattern().IsMatch(trimmed))
        {
            return null;
        }

        var key = trimmed.StartsWith("env:", StringComparison.OrdinalIgnoreCase)
            ? trimmed[4..]
            : trimmed;

        var fromEnv = Environment.GetEnvironmentVariable(key);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            return fromEnv;
        }

        var fromConfig = configuration[key];
        return string.IsNullOrWhiteSpace(fromConfig) ? null : fromConfig;
    }

    /// <summary>
    /// Returns <see langword="true"/> when the referenced secret resolves to a non-empty value.
    /// </summary>
    public bool IsPresent(string? secretReference) => !string.IsNullOrWhiteSpace(Resolve(secretReference));
}
