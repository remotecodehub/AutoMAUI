namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for changing the authenticated user's password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
