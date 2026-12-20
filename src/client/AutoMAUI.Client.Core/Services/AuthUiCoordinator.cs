using System.Net;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Thread-safe, single-flight implementation of <see cref="IAuthUiCoordinator"/> managing startup JWT
/// validation against <c>GET /api/v1/auth/me</c> and ensuring at most one interactive login dialog is
/// displayed at a time even under concurrent HTTP 401 responses.
/// </summary>
/// <param name="authSession">The client authentication session service.</param>
/// <param name="authApiClientFactory">Lazy factory resolving <see cref="IAuthApiClient"/> without circular DI construction.</param>
public sealed class AuthUiCoordinator(
    IAuthSessionService authSession,
    Func<IAuthApiClient> authApiClientFactory) : IAuthUiCoordinator
{
    private readonly Lock _syncLock = new();
    private Task<AuthInitializationState>? _initializationTask;
    private Task<bool>? _activePromptTask;
    private AuthInitializationState _initializationState = AuthInitializationState.NotInitialized;
    private bool _isPromptOpen;
    private string? _intendedRoute;
    private AuthPromptReason? _activePromptReason;
    private string? _activePromptMessage;

    /// <inheritdoc />
    public AuthInitializationState InitializationState
    {
        get { lock (_syncLock) return _initializationState; }
    }

    /// <inheritdoc />
    public bool IsPromptOpen
    {
        get { lock (_syncLock) return _isPromptOpen; }
    }

    /// <inheritdoc />
    public string? IntendedRoute
    {
        get { lock (_syncLock) return _intendedRoute; }
    }

    /// <inheritdoc />
    public AuthPromptReason? ActivePromptReason
    {
        get { lock (_syncLock) return _activePromptReason; }
    }

    /// <inheritdoc />
    public string? ActivePromptMessage
    {
        get { lock (_syncLock) return _activePromptMessage; }
    }

    /// <inheritdoc />
    public event Action? StateChanged;

    /// <inheritdoc />
    public event Func<AuthPromptReason, string?, Task<bool>>? LoginPromptHandler;

    /// <inheritdoc />
    public Task<AuthInitializationState> InitializeSessionAsync(CancellationToken cancellationToken = default)
    {
        Task<AuthInitializationState> task;
        lock (_syncLock)
        {
            if (_initializationState != AuthInitializationState.NotInitialized && _initializationTask is not null)
            {
                return _initializationTask;
            }

            _initializationTask ??= InitializeCoreAsync(cancellationToken);
            task = _initializationTask;
        }

        return task;
    }

    /// <inheritdoc />
    public Task<bool> EnsureAuthenticatedAsync(
        AuthPromptReason reason,
        string? intendedRoute = null,
        string? message = null,
        CancellationToken cancellationToken = default)
    {
        if (authSession.HasInteractiveSession && !authSession.IsSessionExpired && reason != AuthPromptReason.ManualSignIn)
        {
            return Task.FromResult(true);
        }

        Task<bool> promptTask;
        lock (_syncLock)
        {
            if (!string.IsNullOrWhiteSpace(intendedRoute))
            {
                _intendedRoute = intendedRoute;
            }

            if (_activePromptTask is not null && !_activePromptTask.IsCompleted)
            {
                return _activePromptTask;
            }

            var handler = LoginPromptHandler;
            if (handler is null)
            {
                return Task.FromResult(false);
            }

            _isPromptOpen = true;
            _activePromptReason = reason;
            _activePromptMessage = message ?? GetDefaultMessage(reason);
            promptTask = RunPromptAsync(handler, reason, _activePromptMessage);
            _activePromptTask = promptTask;
        }

        StateChanged?.Invoke();
        return promptTask;
    }

    /// <inheritdoc />
    public void NotifyUnauthorized(string? requestPath = null)
    {
        if (IsAuthEndpointPath(requestPath))
        {
            return;
        }

        lock (_syncLock)
        {
            _initializationState = AuthInitializationState.ExpiredSession;
        }

        StateChanged?.Invoke();

        // Single-flight guarded inside EnsureAuthenticatedAsync; concurrent 401s share one dialog.
        _ = EnsureAuthenticatedAsync(
            AuthPromptReason.UnauthorizedResponse,
            message: "Your session expired or was rejected by the server. Sign in again to continue.");
    }

    /// <inheritdoc />
    public string? ConsumeIntendedRoute()
    {
        string? route;
        lock (_syncLock)
        {
            route = _intendedRoute;
            _intendedRoute = null;
        }

        if (route is not null)
        {
            StateChanged?.Invoke();
        }

        return route;
    }

    /// <summary>Performs startup credential restoration and server-side JWT validation.</summary>
    private async Task<AuthInitializationState> InitializeCoreAsync(CancellationToken cancellationToken)
    {
        await authSession.RestoreAsync(cancellationToken);

        var token = authSession.GetAccessToken();
        if (string.IsNullOrWhiteSpace(token))
        {
            var state = authSession.IsSessionExpired
                ? AuthInitializationState.ExpiredSession
                : AuthInitializationState.MissingSession;
            return SetInitializationState(state);
        }

        var authClient = authApiClientFactory();
        var meResult = await authClient.GetMeAsync(cancellationToken);

        if (meResult.IsSuccess && meResult.Value is not null)
        {
            authSession.SetCurrentUser(meResult.Value);
            return SetInitializationState(AuthInitializationState.Authenticated);
        }

        var statusCode = meResult.Error?.StatusCode;
        var errorKind = meResult.Error?.Kind;

        if (statusCode == (int)HttpStatusCode.Unauthorized || errorKind == ApiErrorKind.Unauthorized)
        {
            var wasExpired = authSession.ExpiresAtUtc.HasValue && authSession.ExpiresAtUtc.Value <= DateTimeOffset.UtcNow;
            await authSession.MarkSessionExpiredAsync(cancellationToken);
            return SetInitializationState(wasExpired
                ? AuthInitializationState.ExpiredSession
                : AuthInitializationState.RejectedSession);
        }

        if (errorKind is ApiErrorKind.NetworkUnavailable or ApiErrorKind.ConnectionRefused or ApiErrorKind.Timeout or ApiErrorKind.ConfigurationInvalid)
        {
            return SetInitializationState(AuthInitializationState.ServerUnavailable);
        }

        if (statusCode is (int)HttpStatusCode.NotFound or (int)HttpStatusCode.BadGateway or (int)HttpStatusCode.ServiceUnavailable or (int)HttpStatusCode.GatewayTimeout ||
            errorKind is ApiErrorKind.NotFound or ApiErrorKind.ServiceUnavailable)
        {
            return SetInitializationState(AuthInitializationState.AuthEndpointUnavailable);
        }

        await authSession.MarkSessionExpiredAsync(cancellationToken);
        return SetInitializationState(AuthInitializationState.RejectedSession);
    }

    /// <summary>Executes the UI login prompt delegate and guarantees single-dialog state cleanup.</summary>
    private async Task<bool> RunPromptAsync(
        Func<AuthPromptReason, string?, Task<bool>> handler,
        AuthPromptReason reason,
        string? message)
    {
        try
        {
            var authenticated = await handler(reason, message);
            if (authenticated && authSession.HasInteractiveSession)
            {
                lock (_syncLock)
                {
                    _initializationState = AuthInitializationState.Authenticated;
                }
            }

            return authenticated;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            lock (_syncLock)
            {
                _isPromptOpen = false;
                _activePromptReason = null;
                _activePromptMessage = null;
                _activePromptTask = null;
            }

            StateChanged?.Invoke();
        }
    }

    /// <summary>Updates <see cref="_initializationState"/> and notifies subscribers.</summary>
    private AuthInitializationState SetInitializationState(AuthInitializationState state)
    {
        lock (_syncLock)
        {
            _initializationState = state;
        }

        StateChanged?.Invoke();
        return state;
    }

    /// <summary>Returns <see langword="true"/> for authentication endpoints that handle 401 explicitly without spawning a dialog loop.</summary>
    internal static bool IsAuthEndpointPath(string? requestPath)
    {
        if (string.IsNullOrWhiteSpace(requestPath))
        {
            return false;
        }

        var path = requestPath.Trim();
        return path.Contains("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/api/v1/auth/me", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/api/v1/auth/2fa/login-confirm", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/api/v1/auth/forgot-password", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/api/v1/auth/reset-password", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns a clear default prompt message for each <see cref="AuthPromptReason"/>.</summary>
    private static string GetDefaultMessage(AuthPromptReason reason) => reason switch
    {
        AuthPromptReason.SessionExpired => "Your previous session expired. Sign in to continue.",
        AuthPromptReason.UnauthorizedResponse => "Your session was rejected or expired (HTTP 401). Sign in again to continue.",
        AuthPromptReason.ProtectedRoute => "Sign in with your AutoMAUI account to access this section.",
        AuthPromptReason.StartupUnauthenticated => "Sign in with your AutoMAUI account to get started.",
        _ => "Sign in to your AutoMAUI account."
    };
}
