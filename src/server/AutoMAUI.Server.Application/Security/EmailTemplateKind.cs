namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Identifies the transactional email template category sent by AutoMAUI Server.
/// </summary>
public enum EmailTemplateKind
{
    /// <summary>
    /// Initial first-run Root administrator bootstrap email containing the one-time temporary password.
    /// </summary>
    BootstrapAdminTemporaryPassword = 0,

    /// <summary>
    /// User registration email verification token.
    /// </summary>
    EmailVerification = 1,

    /// <summary>
    /// Password recovery / reset token.
    /// </summary>
    PasswordRecovery = 2,

    /// <summary>
    /// Email-based two-factor authentication activation confirmation code.
    /// </summary>
    TwoFactorActivationCode = 3,

    /// <summary>
    /// Email-based two-factor authentication login one-time code.
    /// </summary>
    TwoFactorLoginCode = 4,

    /// <summary>
    /// Security notification (for example, password changed or 2FA state changed).
    /// </summary>
    SecurityNotification = 5
}
