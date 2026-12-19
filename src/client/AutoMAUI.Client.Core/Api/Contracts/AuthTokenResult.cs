namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Issued JWT Bearer access token and associated user identity metadata.</summary>
public sealed record AuthTokenResult(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    string UserId,
    string Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool MustChangePassword);
