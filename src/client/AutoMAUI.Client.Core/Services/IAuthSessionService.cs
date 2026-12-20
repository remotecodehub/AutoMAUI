using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Manages the client's authenticated Server session (JWT Bearer token or scoped API key)
/// using host-provided <see cref="ISecretStore"/> without persisting credentials in ordinary preferences or logs.
/// </summary>
public interface IAuthSessionService
{
    /// <summary>Gets whether the session currently holds an active non-expired JWT Bearer token or API key.</summary>
    bool IsAuthenticated { get; }

    /// <summary>
    /// Gets whether the session holds an active non-expired interactive user JWT Bearer token
    /// (distinct from a scoped machine API key).
    /// </summary>
    bool HasInteractiveSession => !string.IsNullOrWhiteSpace(GetAccessToken());

    /// <summary>Gets whether the current user must change their temporary password before normal use.</summary>
    bool MustChangePassword { get; }

    /// <summary>Gets whether the current session expired or was rejected with HTTP 401.</summary>
    bool IsSessionExpired { get; }

    /// <summary>Gets whether the active host supports persistent secure token storage (for example, MAUI SecureStorage).</summary>
    bool UsesPersistentSecureStorage { get; }

    /// <summary>Gets the non-secret current authenticated user summary, when loaded.</summary>
    UserSummary? CurrentUser { get; }

    /// <summary>Gets the current JWT expiration timestamp, when authenticated via Bearer token.</summary>
    DateTimeOffset? ExpiresAtUtc { get; }

    /// <summary>Gets the active user email address, when known.</summary>
    string? Email { get; }

    /// <summary>Gets the active RBAC roles, when known.</summary>
    IReadOnlyList<string> Roles { get; }

    /// <summary>Raised whenever authentication state or user profile metadata changes.</summary>
    event Action? SessionChanged;

    /// <summary>Returns the active JWT Bearer token for outgoing requests, or <see langword="null"/> if absent/expired.</summary>
    string? GetAccessToken();

    /// <summary>Returns the active API key for outgoing <c>X-Api-Key</c> requests, or <see langword="null"/> if unset.</summary>
    string? GetApiKey();

    /// <summary>Restores a previously persisted token from <see cref="ISecretStore"/> on hosts that support secure storage.</summary>
    Task RestoreAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a newly issued JWT Bearer token and identity metadata.</summary>
    Task SetTokenAsync(AuthTokenResult token, CancellationToken cancellationToken = default);

    /// <summary>Configures an explicit scoped API key in memory (and secure storage when supported).</summary>
    Task SetApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>Updates the cached non-secret <see cref="UserSummary"/> from <c>GET /api/v1/auth/me</c>.</summary>
    void SetCurrentUser(UserSummary user);

    /// <summary>Marks the current session as expired/unauthorized and clears the cached Bearer token.</summary>
    Task MarkSessionExpiredAsync(CancellationToken cancellationToken = default);

    /// <summary>Signs out and removes stored authentication tokens from memory and <see cref="ISecretStore"/>.</summary>
    Task SignOutAsync(CancellationToken cancellationToken = default);
}
