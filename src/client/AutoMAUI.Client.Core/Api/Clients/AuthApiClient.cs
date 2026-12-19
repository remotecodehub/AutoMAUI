using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Api.Errors;

namespace AutoMAUI.Client.Core.Api.Clients;

/// <summary>Typed HTTP client for AutoMAUI Server <c>/api/v1/auth</c> endpoints.</summary>
/// <param name="httpClient">The configured HTTP client instance.</param>
/// <param name="options">The server API configuration options.</param>
public sealed class AuthApiClient(
    HttpClient httpClient,
    ServerApiOptions options) : IAuthApiClient
{
    /// <inheritdoc />
    public Task<ApiResult<LoginOutcome>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<LoginRequest, LoginOutcome>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/login", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthTokenResult>> ConfirmTwoFactorLoginAsync(
        ConfirmTwoFactorLoginRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ConfirmTwoFactorLoginRequest, AuthTokenResult>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/2fa/login-confirm", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<UserSummary>> GetMeAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<UserSummary>(
            httpClient, options, HttpMethod.Get, "api/v1/auth/me", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> ChangePasswordAsync(
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ChangePasswordRequest, AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/change-password", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> RequestTwoFactorActivationAsync(CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendAsync<AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/2fa/request", options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> ConfirmTwoFactorActivationAsync(
        ConfirmTwoFactorActivationRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ConfirmTwoFactorActivationRequest, AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/2fa/confirm", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> DisableTwoFactorAsync(
        DisableTwoFactorRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<DisableTwoFactorRequest, AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/2fa/disable", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ForgotPasswordRequest, AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/forgot-password", request, options.RequestTimeout, cancellationToken);

    /// <inheritdoc />
    public Task<ApiResult<AuthActionResponse>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default) =>
        ServerApiHttpExecutor.SendJsonAsync<ResetPasswordRequest, AuthActionResponse>(
            httpClient, options, HttpMethod.Post, "api/v1/auth/reset-password", request, options.RequestTimeout, cancellationToken);
}
