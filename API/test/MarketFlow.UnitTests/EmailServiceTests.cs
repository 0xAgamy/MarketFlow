using AwesomeAssertions;
using MarketFlow.Infrastructure.Options;
using MarketFlow.Infrastructure.Services.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MarketFlow.UnitTests;

public class EmailServiceTests
{
    [Fact]
    public async Task SendEmailAsync_throws_when_configuration_is_incomplete()
    {
        var service = new SmtpEmailService(
            Options.Create(new EmailOptions()),
            NullLogger<SmtpEmailService>.Instance);

        var act = async () => await service.SendEmailAsync(
            "user@example.com", "Subject", "Body", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void EmailOptions_bind_the_google_smtp_config_shape()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Host"] = "smtp.gmail.com",
                ["Email:Port"] = "587",
                ["Email:Username"] = "someone@gmail.com",
                ["Email:Password"] = "abcd efgh ijkl mnop",
                ["Email:FromEmail"] = "someone@gmail.com",
                ["Email:FromName"] = "MarketFlow"
            })
            .Build();

        var options = configuration.GetSection("Email").Get<EmailOptions>();

        options.Should().NotBeNull();
        options!.Host.Should().Be("smtp.gmail.com");
        options.Port.Should().Be(587);
        options.UserName.Should().Be("someone@gmail.com");
        options.Password.Should().Be("abcd efgh ijkl mnop");
        options.FromEmail.Should().Be("someone@gmail.com");
        options.FromName.Should().Be("MarketFlow");
    }

    [Fact]
    public async Task SendEmailAsync_logs_error_without_body_when_smtp_unreachable()
    {
        var logger = new CapturingLogger<SmtpEmailService>();
        var service = new SmtpEmailService(
            Options.Create(new EmailOptions
            {
                Host = "localhost",
                Port = 1,
                UserName = "user@example.com",
                Password = "dummy-password",
                FromEmail = "from@example.com"
            }),
            logger);

        await Assert.ThrowsAnyAsync<Exception>(async () => await service.SendEmailAsync(
            "to@example.com", "Subject", "Body with secret code 123456", TestContext.Current.CancellationToken));
        logger.Messages.Should().Contain(m => m.Contains("Failed to send email"));
        logger.Messages.Should().NotContain(m => m.Contains("123456"));
    }
}
