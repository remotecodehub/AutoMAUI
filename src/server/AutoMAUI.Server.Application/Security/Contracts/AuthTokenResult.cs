namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Represents an issued JWT Bearer access token and associated user identity metadata.
/// </summary>
/// <param name="AccessToken">The signed JWT Bearer access token.</param>
/// <param name="TokenType">The token type (<c>Bearer</c>).</param>
/// <param name="ExpiresAtUtc">UTC expiration timestamp of the access token.</param>
/// <param name="UserId">The authenticated user's identifier.</param>
/// <param name="Email">The authenticated user's email address.</param>
/// <param name="Roles">Assigned RBAC role names.</param>
/// <param name="Permissions">Effective granular permission identifiers.</param>
/// <param name="MustChangePassword">Indicates whether the user must change their temporary password.</param>
public sealed record AuthTokenResult(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAtUtc,
    string UserId,
    string Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool MustChangePassword);
