namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for initiating password recovery.</summary>
public sealed record ForgotPasswordRequest(string Email);
