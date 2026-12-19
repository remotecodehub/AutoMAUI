namespace AutoMAUI.Server.Application.Security;

/// <summary>
/// Application-owned abstraction for asynchronous transactional email delivery.
/// Implementations must never log email bodies, tokens, passwords, or SMTP credentials.
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends a transactional email message asynchronously.
    /// </summary>
    /// <param name="recipientEmail">Destination email address.</param>
    /// <param name="templateKind">Categorized template type for safe audit logging.</param>
    /// <param name="subject">Email subject line.</param>
    /// <param name="plainTextBody">Plain-text email body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendAsync(
        string recipientEmail,
        EmailTemplateKind templateKind,
        string subject,
        string plainTextBody,
        CancellationToken cancellationToken = default);
}
