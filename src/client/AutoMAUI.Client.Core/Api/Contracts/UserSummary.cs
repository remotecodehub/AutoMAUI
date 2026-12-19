namespace AutoMAUI.Client.Core.Api.Contracts;

/// <summary>Non-secret summary of an authenticated AutoMAUI Identity user.</summary>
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
