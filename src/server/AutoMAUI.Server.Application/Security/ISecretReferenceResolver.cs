using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Resolves secret references dynamically at execution time from the centralized encrypted <see cref="ISecretStore"/>
/// (<c>secret:...</c>) or legacy environment/configuration variables (<c>env:...</c>) without caching values indefinitely.
/// </summary>
public interface ISecretReferenceResolver
{
    /// <summary>
    /// Synchronously resolves a secret value (supports legacy <c>env:</c> and synchronous callers).
    /// Prefer <see cref="ResolveAsync"/> in asynchronous workflows.
    /// </summary>
    string? Resolve(string? secretReference);

    /// <summary>
    /// Synchronously checks whether a secret reference resolves to a non-empty value without returning the secret.
    /// Prefer <see cref="IsPresentAsync"/> in asynchronous workflows.
    /// </summary>
    bool IsPresent(string? secretReference);

    /// <summary>
    /// Dynamically resolves a secret value from the encrypted store or environment at execution time.
    /// </summary>
    Task<string?> ResolveAsync(string? secretReference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a secret reference is valid and resolves to a non-empty value without returning the secret.
    /// </summary>
    Task<bool> IsPresentAsync(string? secretReference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a secret reference and returns non-secret diagnostics.
    /// </summary>
    Task<SecretReferenceValidationResult> ValidateAsync(string? secretReference, CancellationToken cancellationToken = default);
}
