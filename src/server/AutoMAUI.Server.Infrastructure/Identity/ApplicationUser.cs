using Microsoft.AspNetCore.Identity;

namespace AutoMAUI.Server.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity user entity for AutoMAUI Server, extending <see cref="IdentityUser"/>
/// with operational lifecycle, security audit, and bootstrap metadata without duplicating standard Identity fields.
/// </summary>
public sealed class ApplicationUser : IdentityUser
{
    /// <summary>
    /// Gets or sets a value indicating whether the user account is enabled and permitted to authenticate.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the user must change their temporary password on next use.
    /// </summary>
    public bool MustChangePassword { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the user's email address was verified.
    /// </summary>
    public DateTimeOffset? EmailVerifiedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the user account was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the user's most recent successful login.
    /// </summary>
    public DateTimeOffset? LastLoginAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the user's most recent password change or reset.
    /// </summary>
    public DateTimeOffset? LastPasswordChangeAtUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this account is a system/bootstrap account (such as the initial Root administrator).
    /// </summary>
    public bool IsSystemAccount { get; set; }

    /// <summary>
    /// Gets or sets an optional human-readable display name.
    /// </summary>
    public string? DisplayName { get; set; }
}
