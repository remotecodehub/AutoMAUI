namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for disabling 2FA with password re-authentication.</summary>
public sealed record DisableTwoFactorRequest(string CurrentPassword);
