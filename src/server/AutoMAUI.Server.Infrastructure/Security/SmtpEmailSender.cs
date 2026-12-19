using System.Net;
using System.Net.Mail;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Security;

/// <summary>
/// Production asynchronous SMTP email sender supporting TLS/STARTTLS and structured non-secret logging.
/// Never logs SMTP passwords, email bodies, verification tokens, OTP codes, or temporary passwords.
/// </summary>
/// <param name="options">Configured SMTP options.</param>
/// <param name="logger">Structured logger.</param>
internal sealed class SmtpEmailSender(
    IOptions<SmtpOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    /// <summary>
    /// Sends a transactional email message over SMTP with STARTTLS/TLS.
    /// </summary>
    public async Task SendAsync(
        string recipientEmail,
        EmailTemplateKind templateKind,
        string subject,
        string plainTextBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientEmail);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(plainTextBody);

        var smtp = options.Value;
        if (!smtp.IsConfigured)
        {
            logger.LogError(
                "SMTP email delivery skipped for template {TemplateKind} because SMTP configuration is incomplete.",
                templateKind);
            throw new InvalidOperationException(
                "SMTP is not configured. Set SMTP_HOST, SMTP_PORT, SMTP_USER, and SMTP_PASS before sending transactional emails.");
        }

        var fromAddress = string.IsNullOrWhiteSpace(smtp.FromEmail) ? smtp.User! : smtp.FromEmail;
        var recipientDomain = ExtractDomain(recipientEmail);

        using var message = new MailMessage
        {
            From = new MailAddress(fromAddress, smtp.FromName),
            Subject = subject,
            Body = plainTextBody,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(recipientEmail));

        if (smtp.Port != 587)
        {
            throw new InvalidOperationException(
                "SMTP port 587 is required for explicit STARTTLS.");
        }

        using var client = new SmtpClient(smtp.Host!, smtp.Port)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(smtp.User, smtp.Password),
            Timeout = smtp.TimeoutMilliseconds
        };

        try
        {
            await client.SendMailAsync(message, cancellationToken);
            logger.LogInformation(
                "Delivered transactional email template {TemplateKind} to domain {RecipientDomain} via {SmtpHost}:{SmtpPort}.",
                templateKind,
                recipientDomain,
                smtp.Host,
                smtp.Port);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                "SMTP failure. ExceptionType: {ExceptionType}, HResult: {HResult}, Message: {Message}",
                ex.GetType().FullName,
                ex.HResult,
                ex.Message);

            var current = ex.InnerException;

            while (current is not null)
            {
                logger.LogError(
                    "SMTP inner exception. ExceptionType: {ExceptionType}, HResult: {HResult}, Message: {Message}",
                    current.GetType().FullName,
                    current.HResult,
                    current.Message);

                current = current.InnerException;
            }

            if (ex is SmtpException smtpException)
            {
                logger.LogError(
                    "SMTP StatusCode: {StatusCode}",
                    smtpException.StatusCode);
            }

            throw;
        }
    }

    /// <summary>
    /// Extracts the non-sensitive domain portion of an email address for structured logging.
    /// </summary>
    private static string ExtractDomain(string email)
    {
        var atIndex = email.IndexOf('@', StringComparison.Ordinal);
        return atIndex >= 0 && atIndex < email.Length - 1
            ? email[(atIndex + 1)..]
            : "unknown";
    }
}
