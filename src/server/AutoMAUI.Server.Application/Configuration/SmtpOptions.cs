using System.ComponentModel.DataAnnotations;

namespace AutoMAUI.Server.Application.Configuration;

/// <summary>
/// Strongly typed SMTP configuration options for transactional email delivery (bootstrap admin, verification, 2FA, password recovery).
/// Credentials (<c>SMTP_USER</c>, <c>SMTP_PASS</c>) must be supplied via environment variables or secret providers.
/// </summary>
public sealed class SmtpOptions
{
    /// <summary>
    /// Configuration section name for SMTP settings.
    /// </summary>
    public const string SectionName = "Smtp";

    /// <summary>
    /// Gets or sets the SMTP server host (<c>SMTP_HOST</c>).
    /// </summary>
    public string? Host { get; set; }

    /// <summary>
    /// Gets or sets the SMTP server port (<c>SMTP_PORT</c>, typically 587 for STARTTLS).
    /// </summary>
    [Range(1, 65535)]
    public int Port { get; set; } = 587;

    /// <summary>
    /// Gets or sets the SMTP authentication username (<c>SMTP_USER</c>).
    /// </summary>
    public string? User { get; set; }

    /// <summary>
    /// Gets or sets the SMTP authentication password (<c>SMTP_PASS</c>). Never logged or exposed.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Gets or sets the sender email address (<c>SMTP_FROM_EMAIL</c>). Defaults to <see cref="User"/> when omitted.
    /// </summary>
    public string? FromEmail { get; set; }

    /// <summary>
    /// Gets or sets the sender display name (<c>SMTP_FROM_NAME</c>).
    /// </summary>
    public string FromName { get; set; } = "AutoMAUI Server";

    /// <summary>
    /// Gets or sets a value indicating whether TLS/STARTTLS encryption is required. Defaults to <see langword="true"/>.
    /// </summary>
    public bool UseStartTls { get; set; } = true;

    /// <summary>
    /// Gets or sets the SMTP send timeout in milliseconds.
    /// </summary>
    [Range(1000, 120_000)]
    public int TimeoutMilliseconds { get; set; } = 15_000;

    /// <summary>
    /// Gets a value indicating whether the minimum required SMTP configuration is present.
    /// </summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        Port is >= 1 and <= 65535 &&
        !string.IsNullOrWhiteSpace(User) &&
        !string.IsNullOrWhiteSpace(Password);
}
