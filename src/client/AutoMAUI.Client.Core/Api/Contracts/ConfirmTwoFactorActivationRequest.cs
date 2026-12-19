namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for confirming email-based 2FA activation.</summary>
public sealed record ConfirmTwoFactorActivationRequest(string Code);
