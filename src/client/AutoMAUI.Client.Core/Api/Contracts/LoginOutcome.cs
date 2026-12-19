namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Result of a primary email/password login attempt.</summary>
public sealed record LoginOutcome(
    bool RequiresTwoFactor,
    string? TwoFactorChallengeToken = null,
    AuthTokenResult? Token = null);
