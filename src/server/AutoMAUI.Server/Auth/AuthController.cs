using System.Security.Claims;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Host;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AutoMAUI.Server.Auth;

/// <summary>
/// Versioned REST API for ASP.NET Core Identity registration, email verification, JWT login,
/// email-based two-factor authentication, password recovery, and password management.
/// </summary>
/// <param name="authService">Application authentication service.</param>
[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>
    /// Registers a new user in an unverified state and sends an email verification token.
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> RegisterAsync(
        [FromBody] RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(
            request.Email,
            request.Password,
            request.DisplayName,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, id => StatusCode(StatusCodes.Status201Created, new
        {
            userId = id,
            message = "Account registered. Check your email for the verification token before signing in."
        }));
    }

    /// <summary>
    /// Verifies a user's email address using an Identity confirmation token.
    /// </summary>
    [HttpPost("verify-email")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> VerifyEmailAsync(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.VerifyEmailAsync(
            request.Email,
            request.Token,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, _ => Ok(new { verified = true, message = "Email address verified successfully." }));
    }

    /// <summary>
    /// Authenticates using email and password, returning a JWT Bearer token or an email-based 2FA challenge.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> LoginAsync(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(
            request.Email,
            request.Password,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>
    /// Completes an email-based two-factor authentication login challenge and issues a JWT Bearer token.
    /// </summary>
    [HttpPost("2fa/login-confirm")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> ConfirmTwoFactorLoginAsync(
        [FromBody] ConfirmTwoFactorLoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.ConfirmTwoFactorLoginAsync(
            request.ChallengeToken,
            request.Code,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, Ok);
    }

    /// <summary>
    /// Initiates email-based two-factor authentication activation by sending an OTP code to the authenticated user's email.
    /// </summary>
    [HttpPost("2fa/request")]
    [Authorize]
    public async Task<IActionResult> RequestTwoFactorActivationAsync(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (userId is null) return Unauthorized();

        var result = await authService.RequestTwoFactorActivationAsync(userId, GetClientIp(), cancellationToken);
        return MapResult(result, _ => Ok(new { sent = true, message = "Two-factor activation code sent to your email." }));
    }

    /// <summary>
    /// Confirms the activation OTP code and enables email-based two-factor authentication.
    /// </summary>
    [HttpPost("2fa/confirm")]
    [Authorize]
    public async Task<IActionResult> ConfirmTwoFactorActivationAsync(
        [FromBody] ConfirmTwoFactorActivationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (userId is null) return Unauthorized();

        var result = await authService.ConfirmTwoFactorActivationAsync(userId, request.Code, GetClientIp(), cancellationToken);
        return MapResult(result, _ => Ok(new { twoFactorEnabled = true }));
    }

    /// <summary>
    /// Disables email-based two-factor authentication after verifying the current password.
    /// </summary>
    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableTwoFactorAsync(
        [FromBody] DisableTwoFactorRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (userId is null) return Unauthorized();

        var result = await authService.DisableTwoFactorAsync(userId, request.CurrentPassword, GetClientIp(), cancellationToken);
        return MapResult(result, _ => Ok(new { twoFactorEnabled = false }));
    }

    /// <summary>
    /// Initiates password recovery without disclosing whether an email address is registered.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> ForgotPasswordAsync(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await authService.ForgotPasswordAsync(request.Email, GetClientIp(), cancellationToken);
        return Ok(new { message = "If the account exists and is verified, a password recovery email has been sent." });
    }

    /// <summary>
    /// Resets a user's password using a valid Identity password reset token.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(ServerHostExtensions.AuthRateLimitPolicyName)]
    public async Task<IActionResult> ResetPasswordAsync(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authService.ResetPasswordAsync(
            request.Email,
            request.Token,
            request.NewPassword,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, _ => Ok(new { reset = true, message = "Password has been reset successfully." }));
    }

    /// <summary>
    /// Changes the authenticated user's password and clears <c>MustChangePassword</c>.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePasswordAsync(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (userId is null) return Unauthorized();

        var result = await authService.ChangePasswordAsync(
            userId,
            request.CurrentPassword,
            request.NewPassword,
            GetClientIp(),
            cancellationToken);

        return MapResult(result, _ => Ok(new { changed = true, mustChangePassword = false }));
    }

    /// <summary>
    /// Returns the authenticated user's non-secret profile summary.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> MeAsync(CancellationToken cancellationToken)
    {
        var userId = GetAuthenticatedUserId();
        if (userId is null) return Unauthorized();

        var result = await authService.GetUserAsync(userId, cancellationToken);
        return MapResult(result, Ok);
    }

    /// <summary>
    /// Extracts the authenticated user ID from the current claims principal.
    /// </summary>
    private string? GetAuthenticatedUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Extracts the client remote IP address for audit logging.
    /// </summary>
    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>
    /// Maps an <see cref="ApplicationResult{T}"/> to standard ASP.NET Core Problem Details or success responses.
    /// </summary>
    private IActionResult MapResult<T>(ApplicationResult<T> result, Func<T, IActionResult> onSuccess)
    {
        if (result.IsSuccess)
        {
            return onSuccess(result.Value!);
        }

        return result.ErrorKind switch
        {
            ApplicationErrorKind.NotFound => Problem(title: "Not Found", detail: result.ErrorMessage, statusCode: StatusCodes.Status404NotFound),
            ApplicationErrorKind.Conflict => Problem(title: "Conflict", detail: result.ErrorMessage, statusCode: StatusCodes.Status409Conflict),
            ApplicationErrorKind.Validation => ValidationProblem(new ValidationProblemDetails(
                result.ValidationErrors
                    .GroupBy(static e => e.Field)
                    .ToDictionary(static g => g.Key, static g => g.Select(static e => e.Message).ToArray()))
            {
                Title = "Authentication Validation Failed",
                Detail = result.ErrorMessage,
                Status = StatusCodes.Status400BadRequest
            }),
            _ => Problem(title: "Authentication Service Error", detail: result.ErrorMessage, statusCode: StatusCodes.Status503ServiceUnavailable)
        };
    }

    /// <summary>Request payload for user registration.</summary>
    public sealed record RegisterRequest(string Email, string Password, string? DisplayName = null);

    /// <summary>Request payload for email verification.</summary>
    public sealed record VerifyEmailRequest(string Email, string Token);

    /// <summary>Request payload for email/password login.</summary>
    public sealed record LoginRequest(string Email, string Password);

    /// <summary>Request payload for completing an email-based 2FA login challenge.</summary>
    public sealed record ConfirmTwoFactorLoginRequest(string ChallengeToken, string Code);

    /// <summary>Request payload for confirming 2FA activation.</summary>
    public sealed record ConfirmTwoFactorActivationRequest(string Code);

    /// <summary>Request payload for disabling 2FA with password re-authentication.</summary>
    public sealed record DisableTwoFactorRequest(string CurrentPassword);

    /// <summary>Request payload for password recovery initiation.</summary>
    public sealed record ForgotPasswordRequest(string Email);

    /// <summary>Request payload for password reset completion.</summary>
    public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);

    /// <summary>Request payload for authenticated password change.</summary>
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
}
