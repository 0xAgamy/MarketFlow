using MailKit.Net.Smtp;
using MailKit.Security;
using MarketFlow.Application.Interfaces.Email;
using MarketFlow.Infrastructure.Logging;
using MarketFlow.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MarketFlow.Infrastructure.Services.Email;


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

            var password = emailOptions.Password.Replace(" ", string.Empty);
            await client.AuthenticateAsync(emailOptions.UserName, password, cancellationToken);

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug("Email send to {To} was cancelled", SafeLog.MaskEmail(to));
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send email to {To} with subject {Subject}", SafeLog.MaskEmail(to), subject);
            throw;
        }

        logger.LogInformation("Email sent to {To} with subject {Subject}.", SafeLog.MaskEmail(to), subject);
    }
}
