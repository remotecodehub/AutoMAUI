namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Represents the result of a primary email/password login attempt, which either issues a JWT token
/// or requires completion of an email-based two-factor authentication challenge.
/// </summary>
/// <param name="RequiresTwoFactor">True when a 2FA email OTP challenge must be completed before issuing a JWT.</param>
/// <param name="TwoFactorChallengeToken">Short-lived single-use challenge identifier when <paramref name="RequiresTwoFactor"/> is true.</param>
/// <param name="Token">Issued JWT token when login completes without a pending 2FA challenge.</param>
public sealed record LoginOutcome(
    bool RequiresTwoFactor,
    string? TwoFactorChallengeToken = null,
    AuthTokenResult? Token = null);
