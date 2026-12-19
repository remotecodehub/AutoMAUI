namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Request payload for email/password authentication via <c>POST /api/v1/auth/login</c>.</summary>
/// <param name="Email">The user's email address.</param>
/// <param name="Password">The user's password (never persisted or logged).</param>
public sealed record LoginRequest(string Email, string Password);
