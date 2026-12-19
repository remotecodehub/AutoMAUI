namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Resolves externalized secret references (such as environment variable names) at runtime without storing raw secrets in the database.
/// </summary>
public interface ISecretReferenceResolver
{
    /// <summary>
    /// Attempts to resolve a secret value from an external secret reference key.
    /// </summary>
    /// <param name="secretReference">The secret reference identifier (for example, <c>env:RUNPOD_API_KEY_ALT</c> or <c>RUNPOD_API_KEY</c>).</param>
    /// <returns>The resolved secret value if present and non-empty; otherwise <see langword="null"/>.</returns>
    string? Resolve(string? secretReference);

    /// <summary>
    /// Checks whether a secret reference resolves to a non-empty value without returning the secret.
    /// </summary>
    /// <param name="secretReference">The secret reference identifier.</param>
    /// <returns><see langword="true"/> when the referenced secret is present and non-empty.</returns>
    bool IsPresent(string? secretReference);
}
