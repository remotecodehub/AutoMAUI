namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// One-time response returned only when a new API key is created. The plaintext key is never stored or returned again.
/// </summary>
/// <param name="Metadata">Persisted non-secret API key metadata.</param>
/// <param name="PlaintextKey">One-time plaintext API key to be presented in <c>X-Api-Key</c>.</param>
public sealed record ApiKeyCreationResult(
    ApiKeyMetadata Metadata,
    string PlaintextKey);
