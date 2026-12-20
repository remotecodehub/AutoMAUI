using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Thread-safe implementation of <see cref="IAuthSessionService"/> delegating secret persistence to <see cref="ISecretStore"/>.
/// On MAUI this persists tokens in OS secure storage; on WebAssembly and CLI it stays strictly in memory.
/// </summary>
/// <param name="secretStore">The host-provided secret store.</param>
public sealed class AuthSessionService(ISecretStore secretStore) : IAuthSessionService
{
    /// <summary>Secret store key for the JWT Bearer access token.</summary>
    internal const string AccessTokenSecretKey = "automaui_auth_access_token";

    /// <summary>Secret store key for an optional scoped API key.</summary>
    internal const string ApiKeySecretKey = "automaui_auth_api_key";

    /// <summary>Synchronization lock protecting mutable session fields.</summary>
    private readonly Lock _syncLock = new();

    /// <summary>Cached JWT Bearer access token in memory.</summary>
    private string? _accessToken;

    /// <summary>Cached optional scoped API key in memory.</summary>
    private string? _apiKey;

    /// <summary>Cached JWT expiration timestamp.</summary>
    private DateTimeOffset? _expiresAtUtc;

    /// <summary>Cached non-secret user summary.</summary>
    private UserSummary? _currentUser;

    /// <summary>Cached user email from token or profile.</summary>
    private string? _email;

    /// <summary>Cached RBAC roles from token or profile.</summary>
    private IReadOnlyList<string> _roles = [];

    /// <summary>Cached mandatory password-change flag.</summary>
    private bool _mustChangePassword;

    /// <summary>Tracks whether a previously active session expired or was rejected with HTTP 401.</summary>
    private bool _isSessionExpired;

    /// <inheritdoc />
    public event Action? SessionChanged;

    /// <inheritdoc />
    public bool UsesPersistentSecureStorage => secretStore.IsSupported;

    /// <inheritdoc />
    public bool IsAuthenticated
    {
        get
        {
            lock (_syncLock)
            {
                return HasValidTokenUnsafe() || !string.IsNullOrWhiteSpace(_apiKey);
            }
        }
    }

    /// <inheritdoc />
    public bool HasInteractiveSession
    {
        get
        {
            lock (_syncLock)
            {
                return HasValidTokenUnsafe();
            }
        }
    }

    /// <inheritdoc />
    public bool MustChangePassword
    {
        get
        {
            lock (_syncLock)
            {
                return _currentUser?.MustChangePassword ?? _mustChangePassword;
            }
        }
    }

    /// <inheritdoc />
    public bool IsSessionExpired
    {
        get
        {
            lock (_syncLock)
            {
                return _isSessionExpired;
            }
        }
    }

    /// <inheritdoc />
    public UserSummary? CurrentUser
    {
        get
        {
            lock (_syncLock)
            {
                return _currentUser;
            }
        }
    }

    /// <inheritdoc />
    public DateTimeOffset? ExpiresAtUtc
    {
        get
        {
            lock (_syncLock)
            {
                return _expiresAtUtc;
            }
        }
    }

    /// <inheritdoc />
    public string? Email
    {
        get
        {
            lock (_syncLock)
            {
                return _currentUser?.Email ?? _email;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Roles
    {
        get
        {
            lock (_syncLock)
            {
                return _currentUser?.Roles ?? _roles;
            }
        }
    }

    /// <inheritdoc />
    public string? GetAccessToken()
    {
        lock (_syncLock)
        {
            return HasValidTokenUnsafe() ? _accessToken : null;
        }
    }

    /// <inheritdoc />
    public string? GetApiKey()
    {
        lock (_syncLock)
        {
            return string.IsNullOrWhiteSpace(_apiKey) ? null : _apiKey;
        }
    }

    /// <inheritdoc />
    public async Task RestoreAsync(CancellationToken cancellationToken = default)
    {
        if (!secretStore.IsSupported)
        {
            return;
        }

        var storedToken = await secretStore.GetAsync(AccessTokenSecretKey, cancellationToken);
        var storedApiKey = await secretStore.GetAsync(ApiKeySecretKey, cancellationToken);

        var changed = false;
        lock (_syncLock)
        {
            if (!string.IsNullOrWhiteSpace(storedToken) && string.IsNullOrWhiteSpace(_accessToken))
            {
                _accessToken = storedToken;
                _isSessionExpired = false;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(storedApiKey) && string.IsNullOrWhiteSpace(_apiKey))
            {
                _apiKey = storedApiKey;
                changed = true;
            }
        }

        if (changed)
        {
            SessionChanged?.Invoke();
        }
    }

    /// <inheritdoc />
    public async Task SetTokenAsync(AuthTokenResult token, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        lock (_syncLock)
        {
            _accessToken = token.AccessToken;
            _expiresAtUtc = token.ExpiresAtUtc;
            _email = token.Email;
            _roles = token.Roles;
            _mustChangePassword = token.MustChangePassword;
            _isSessionExpired = false;
        }

        if (secretStore.IsSupported)
        {
            await secretStore.SetAsync(AccessTokenSecretKey, token.AccessToken, cancellationToken);
        }

        SessionChanged?.Invoke();
    }

    /// <inheritdoc />
    public async Task SetApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        var trimmed = apiKey.Trim();

        lock (_syncLock)
        {
            _apiKey = trimmed;
            _isSessionExpired = false;
        }

        if (secretStore.IsSupported)
        {
            await secretStore.SetAsync(ApiKeySecretKey, trimmed, cancellationToken);
        }

        SessionChanged?.Invoke();
    }

    /// <inheritdoc />
    public void SetCurrentUser(UserSummary user)
    {
        ArgumentNullException.ThrowIfNull(user);

        lock (_syncLock)
        {
            _currentUser = user;
            _email = user.Email;
            _roles = user.Roles;
            _mustChangePassword = user.MustChangePassword;
            _isSessionExpired = false;
        }

        SessionChanged?.Invoke();
    }

    /// <inheritdoc />
    public async Task MarkSessionExpiredAsync(CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            _accessToken = null;
            _expiresAtUtc = null;
            _currentUser = null;
            _email = null;
            _roles = [];
            _mustChangePassword = false;
            _isSessionExpired = true;
        }

        if (secretStore.IsSupported)
        {
            await secretStore.RemoveAsync(AccessTokenSecretKey, cancellationToken);
        }

        SessionChanged?.Invoke();
    }

    /// <inheritdoc />
    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        lock (_syncLock)
        {
            _accessToken = null;
            _apiKey = null;
            _expiresAtUtc = null;
            _currentUser = null;
            _email = null;
            _roles = [];
            _mustChangePassword = false;
            _isSessionExpired = false;
        }

        if (secretStore.IsSupported)
        {
            await secretStore.RemoveAsync(AccessTokenSecretKey, cancellationToken);
            await secretStore.RemoveAsync(ApiKeySecretKey, cancellationToken);
        }

        SessionChanged?.Invoke();
    }

    /// <summary>Evaluates whether an active, non-expired JWT Bearer token is held while holding <see cref="_syncLock"/>.</summary>
    private bool HasValidTokenUnsafe()
    {
        if (string.IsNullOrWhiteSpace(_accessToken))
        {
            return false;
        }

        return !_expiresAtUtc.HasValue || _expiresAtUtc.Value > DateTimeOffset.UtcNow;
    }
}
