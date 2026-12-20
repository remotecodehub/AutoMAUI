namespace AutoMAUI.Client.Core.Services;

/// <summary>
/// Coordinates interactive session startup validation, single-dialog login prompting,
/// and global HTTP 401 handling across MAUI and Blazor WebAssembly hosts.
/// </summary>
public interface IAuthUiCoordinator
{
    /// <summary>Gets the outcome of startup session restoration and Server validation.</summary>
    AuthInitializationState InitializationState { get; }

    /// <summary>Gets whether an interactive login prompt is currently open.</summary>
    bool IsPromptOpen { get; }

    /// <summary>Gets the intended relative route preserved before prompting for authentication, if any.</summary>
    string? IntendedRoute { get; }

    /// <summary>Gets the reason for the currently active login prompt, if any.</summary>
    AuthPromptReason? ActivePromptReason { get; }

    /// <summary>Gets the user-facing context message for the active login prompt, if any.</summary>
    string? ActivePromptMessage { get; }

    /// <summary>Raised whenever initialization state, prompt state, or intended route changes.</summary>
    event Action? StateChanged;

    /// <summary>
    /// Host UI hook invoked when a single interactive login dialog should be displayed.
    /// Returns <see langword="true"/> when the user completes authentication, or <see langword="false"/> if dismissed.
    /// </summary>
    event Func<AuthPromptReason, string?, Task<bool>>? LoginPromptHandler;

    /// <summary>
    /// Restores persisted credentials and validates any restored JWT against <c>GET /api/v1/auth/me</c>.
    /// Concurrent callers share a single in-flight initialization operation.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resulting <see cref="AuthInitializationState"/>.</returns>
    Task<AuthInitializationState> InitializeSessionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures the user holds an active interactive session, opening at most one login dialog even under
    /// concurrent calls (for example, multiple parallel HTTP 401 responses).
    /// </summary>
    /// <param name="reason">Why interactive authentication is needed.</param>
    /// <param name="intendedRoute">Optional relative route to preserve for post-login continuation.</param>
    /// <param name="message">Optional context message shown inside the login dialog.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> if authenticated; otherwise <see langword="false"/>.</returns>
    Task<bool> EnsureAuthenticatedAsync(
        AuthPromptReason reason,
        string? intendedRoute = null,
        string? message = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Notifies the coordinator that a protected API request returned HTTP 401 Unauthorized.
    /// Triggers the single-dialog login prompt without stacking dialogs or creating redirect loops.
    /// </summary>
    /// <param name="requestPath">Optional request path that returned HTTP 401.</param>
    void NotifyUnauthorized(string? requestPath = null);

    /// <summary>Consumes and clears the preserved intended route after successful sign-in.</summary>
    string? ConsumeIntendedRoute();
}
