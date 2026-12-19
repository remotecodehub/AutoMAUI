namespace AutoMAUI.Server.Application.Security.Contracts;

/// <summary>
/// Non-secret administrative summary of an AutoMAUI Identity user.
/// </summary>
/// <param name="UserId">The user's stable identifier.</param>
/// <param name="Email">The user's email address.</param>
/// <param name="DisplayName">Optional display name.</param>
/// <param name="EmailConfirmed">Whether the email address has been verified.</param>
/// <param name="TwoFactorEnabled">Whether email-based 2FA is active.</param>
/// <param name="IsEnabled">Whether the account is enabled.</param>
/// <param name="MustChangePassword">Whether a password change is required.</param>
/// <param name="IsSystemAccount">Whether the account is a system/bootstrap account.</param>
/// <param name="Roles">Assigned RBAC role names.</param>
/// <param name="CreatedAtUtc">UTC creation timestamp.</param>
/// <param name="LastLoginAtUtc">Optional UTC last login timestamp.</param>
public sealed record UserSummary(
    string UserId,
    string Email,
    string? DisplayName,
    bool EmailConfirmed,
    bool TwoFactorEnabled,
    bool IsEnabled,
    bool MustChangePassword,
    bool IsSystemAccount,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc);
