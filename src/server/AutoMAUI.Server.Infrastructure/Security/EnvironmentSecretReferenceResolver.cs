using System.Text.RegularExpressions;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Application.Security.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Dynamically resolves secret references from the persistent encrypted <see cref="ISecretStore"/> (<c>secret:...</c>)
/// or legacy environment/configuration variables (<c>env:...</c>) at execution time without caching secret values.
/// </summary>
internal sealed partial class EnvironmentSecretReferenceResolver(
    IConfiguration configuration,
    IServiceScopeFactory? scopeFactory = null,
    TimeProvider? timeProvider = null) : ISecretReferenceResolver
{
    /// <summary>
    /// Allowed legacy environment variable reference pattern.
    /// </summary>
    [GeneratedRegex(@"^(?:env:)?[A-Za-z][A-Za-z0-9_:.-]{1,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedEnvReferencePattern();

    /// <summary>
    /// Synchronously resolves a secret reference (supports legacy <c>env:</c> and falls back to scoped <see cref="ISecretStore"/> lookup).
    /// </summary>
    public string? Resolve(string? secretReference)
    {
        if (string.IsNullOrWhiteSpace(secretReference))
        {
            return null;
        }

        var trimmed = secretReference.Trim();
        if (IsSecretStoreReference(trimmed))
        {
            return ResolveAsync(trimmed).GetAwaiter().GetResult();
        }

        return ResolveFromEnvironment(trimmed);
    }

    /// <summary>
    /// Synchronously checks whether a secret reference resolves to a non-empty value without exposing the secret.
    /// </summary>
    public bool IsPresent(string? secretReference) =>
        IsPresentAsync(secretReference).GetAwaiter().GetResult();

    /// <summary>
    /// Dynamically resolves a secret value at execution time from <see cref="ISecretStore"/> (<c>secret:...</c>)
    /// or legacy environment/configuration (<c>env:...</c>).
    /// </summary>
    public async Task<string?> ResolveAsync(string? secretReference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(secretReference))
        {
            return null;
        }

        var trimmed = secretReference.Trim();
        if (IsSecretStoreReference(trimmed))
        {
            if (scopeFactory is null)
            {
                return null;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var secretStore = scope.ServiceProvider.GetRequiredService<ISecretStore>();
            return await secretStore.GetValueAsync(trimmed, cancellationToken);
        }

        return ResolveFromEnvironment(trimmed);
    }

    /// <summary>
    /// Checks whether a secret reference resolves to a non-empty value without exposing the secret.
    /// </summary>
    public async Task<bool> IsPresentAsync(string? secretReference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(secretReference))
        {
            return false;
        }

        var trimmed = secretReference.Trim();
        if (IsSecretStoreReference(trimmed))
        {
            if (scopeFactory is null)
            {
                return false;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var secretStore = scope.ServiceProvider.GetRequiredService<ISecretStore>();
            return await secretStore.ExistsAsync(trimmed, cancellationToken);
        }

        return !string.IsNullOrWhiteSpace(ResolveFromEnvironment(trimmed));
    }

    /// <summary>
    /// Validates a secret reference (<c>secret:...</c> or legacy <c>env:...</c>) and returns safe diagnostics.
    /// </summary>
    public async Task<SecretReferenceValidationResult> ValidateAsync(
        string? secretReference,
        CancellationToken cancellationToken = default)
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var trimmed = (secretReference ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return new SecretReferenceValidationResult(
                string.Empty,
                "Invalid",
                IsValid: false,
                "Secret reference is required.",
                now);
        }

        if (IsSecretStoreReference(trimmed))
        {
            var normalized = EncryptedSecretStore.NormalizeReference(trimmed);
            if (!EncryptedSecretStore.IsValidSecretReference(normalized))
            {
                return new SecretReferenceValidationResult(
                    trimmed,
                    "Invalid",
                    IsValid: false,
                    "Secret store reference syntax is invalid. Expected 'secret:<name>'.",
                    now);
            }

            var exists = await IsPresentAsync(normalized, cancellationToken);
            return new SecretReferenceValidationResult(
                normalized,
                "SecretStore",
                IsValid: exists,
                exists
                    ? $"Encrypted secret '{normalized}' exists in the centralized Secret Store."
                    : $"Encrypted secret '{normalized}' was not found in the centralized Secret Store.",
                now);
        }

        if (!AllowedEnvReferencePattern().IsMatch(trimmed))
        {
            return new SecretReferenceValidationResult(
                trimmed,
                "Invalid",
                IsValid: false,
                "Secret reference must start with 'secret:' or 'env:' and use valid identifier characters.",
                now);
        }

        var present = !string.IsNullOrWhiteSpace(ResolveFromEnvironment(trimmed));
        return new SecretReferenceValidationResult(
            trimmed,
            "Environment",
            IsValid: present,
            present
                ? $"Legacy environment secret reference '{trimmed}' resolved successfully."
                : $"Legacy environment secret reference '{trimmed}' is not set in the runtime environment.",
            now);
    }

    /// <summary>
    /// Returns <see langword="true"/> when the reference targets the centralized encrypted secret store.
    /// </summary>
    internal static bool IsSecretStoreReference(string reference) =>
        reference.StartsWith(ISecretStore.ReferencePrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves a legacy <c>env:</c> or bare environment/configuration key.
    /// </summary>
    private string? ResolveFromEnvironment(string trimmed)
    {
        if (!AllowedEnvReferencePattern().IsMatch(trimmed))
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
}
