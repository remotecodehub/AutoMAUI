namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for resetting a password using a valid recovery token.</summary>
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
