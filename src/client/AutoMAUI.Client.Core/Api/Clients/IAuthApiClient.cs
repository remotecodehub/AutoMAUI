using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client contract for <c>/api/v1/auth</c> authentication and account security endpoints.</summary>
public interface IAuthApiClient
{
    /// <summary>Authenticates via <c>POST /api/v1/auth/login</c>.</summary>
    Task<ApiResult<LoginOutcome>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Completes an email 2FA login challenge via <c>POST /api/v1/auth/2fa/login-confirm</c>.</summary>
    Task<ApiResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(ConfirmTwoFactorLoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Retrieves the authenticated user's summary via <c>GET /api/v1/auth/me</c>.</summary>
    Task<ApiResult<UserSummary>> GetMeAsync(CancellationToken cancellationToken = default);

    /// <summary>Changes the authenticated user's password via <c>POST /api/v1/auth/change-password</c>.</summary>
    Task<ApiResult<AuthActionResponse>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>Requests an email 2FA activation OTP via <c>POST /api/v1/auth/2fa/request</c>.</summary>
    Task<ApiResult<AuthActionResponse>> RequestTwoFactorActivationAsync(CancellationToken cancellationToken = default);

    /// <summary>Confirms email 2FA activation via <c>POST /api/v1/auth/2fa/confirm</c>.</summary>
    Task<ApiResult<AuthActionResponse>> ConfirmTwoFactorActivationAsync(ConfirmTwoFactorActivationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Disables email 2FA via <c>POST /api/v1/auth/2fa/disable</c>.</summary>
    Task<ApiResult<AuthActionResponse>> DisableTwoFactorAsync(DisableTwoFactorRequest request, CancellationToken cancellationToken = default);

    /// <summary>Initiates password recovery via <c>POST /api/v1/auth/forgot-password</c>.</summary>
    Task<ApiResult<AuthActionResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>Resets a password with a recovery token via <c>POST /api/v1/auth/reset-password</c>.</summary>
    Task<ApiResult<AuthActionResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);
}
