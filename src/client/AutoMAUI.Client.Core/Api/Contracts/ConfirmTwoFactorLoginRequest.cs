namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for completing an email-based 2FA login challenge.</summary>
public sealed record ConfirmTwoFactorLoginRequest(string ChallengeToken, string Code);
