using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security.Contracts;

namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Application service orchestrating ASP.NET Core Identity authentication, registration, email verification,
/// email-based two-factor authentication, password lifecycle, and RBAC user administration.
/// </summary>
public interface IAuthService
{
    /// <summary>
    /// Registers a new user in an unverified state and sends an email verification token.
    /// </summary>
    Task<ApplicationResult<string>> RegisterAsync(
        string email,
        string password,
        string? displayName,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirms a user's email address using an Identity-issued verification token.
    /// </summary>
    Task<ApplicationResult<bool>> VerifyEmailAsync(
        string email,
        string token,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Authenticates a user using email and password, issuing a JWT token or initiating an email-based 2FA challenge.
    /// </summary>
    Task<ApplicationResult<LoginOutcome>> LoginAsync(
        string email,
        string password,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes an email-based two-factor login challenge using the challenge token and one-time email code.
    /// </summary>
    Task<ApplicationResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(
        string challengeToken,
        string code,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Initiates email-based two-factor authentication activation by sending a confirmation OTP code.
    /// </summary>
    Task<ApplicationResult<bool>> RequestTwoFactorActivationAsync(
        string userId,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Confirms and enables email-based two-factor authentication after verifying the activation OTP code.
    /// </summary>
    Task<ApplicationResult<bool>> ConfirmTwoFactorActivationAsync(
        string userId,
        string code,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Disables email-based two-factor authentication after re-authenticating with the user's current password.
    /// </summary>
    Task<ApplicationResult<bool>> DisableTwoFactorAsync(
        string userId,
        string currentPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Initiates password recovery by sending a reset token when the account exists, while always returning a non-enumerating success response.
    /// </summary>
    Task<ApplicationResult<bool>> ForgotPasswordAsync(
        string email,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resets a user's password using a valid Identity password reset token.
    /// </summary>
    Task<ApplicationResult<bool>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the authenticated user's password and clears <c>MustChangePassword</c>.
    /// </summary>
    Task<ApplicationResult<bool>> ChangePasswordAsync(
        string userId,
        string currentPassword,
        string newPassword,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a summary for the specified user.
    /// </summary>
    Task<ApplicationResult<UserSummary>> GetUserAsync(
        string userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all registered users (for authorized administrators).
    /// </summary>
    Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces a target user's assigned RBAC roles while protecting Root against demotion/removal and preventing privilege escalation.
    /// </summary>
    Task<ApplicationResult<UserSummary>> AssignRolesAsync(
        string actorUserId,
        bool actorIsRoot,
        string targetUserId,
        IReadOnlyList<string> roles,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables or disables a target user account while preventing disabling Root accounts.
    /// </summary>
    Task<ApplicationResult<UserSummary>> SetUserEnabledAsync(
        string actorUserId,
        string targetUserId,
        bool isEnabled,
        string? ipAddress,
        CancellationToken cancellationToken = default);
}
