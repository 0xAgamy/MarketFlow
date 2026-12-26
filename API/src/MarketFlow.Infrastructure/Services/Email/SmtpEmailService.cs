using MailKit.Net.Smtp;
using MailKit.Security;
using MarketFlow.Application.Interfaces.Email;
using MarketFlow.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MarketFlow.Infrastructure.Services.Email;

/// <summary>
/// The single email sending path: MailKit over SMTP with STARTTLS + authentication
/// (Google SMTP: smtp.gmail.com:587 with an App Password).
/// </summary>
public class SmtpEmailService(
    IOptions<EmailOptions> options,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    public async Task SendEmailAsync(
        string to,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
    {
        var emailOptions = options.Value;

        if (string.IsNullOrWhiteSpace(emailOptions.Host)
            || string.IsNullOrWhiteSpace(emailOptions.UserName)
            || string.IsNullOrWhiteSpace(emailOptions.Password)
            || string.IsNullOrWhiteSpace(emailOptions.FromEmail))
        {
            throw new InvalidOperationException(
                "Email configuration is incomplete: Email:Host, Email:Username, Email:Password and Email:FromEmail are required.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(emailOptions.FromName, emailOptions.FromEmail));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        try
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(emailOptions.Host, emailOptions.Port, SecureSocketOptions.StartTls, cancellationToken);

            // Google App Passwords are displayed grouped with spaces; the real password has none.
            var password = emailOptions.Password.Replace(" ", string.Empty);
            await client.AuthenticateAsync(emailOptions.UserName, password, cancellationToken);

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception ex)
        {
            // Never log the body: it may contain OTP/reset codes.
            logger.LogError(ex, "Failed to send email to {To} with subject {Subject}", to, subject);
            throw;
        }

        logger.LogInformation("Email sent to {To} with subject {Subject}.", to, subject);
    }
}
