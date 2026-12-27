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

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SendEmailAsync("user@example.com", "Subject", "Body", TestContext.Current.CancellationToken));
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

        Assert.NotNull(options);
        Assert.Equal("smtp.gmail.com", options.Host);
        Assert.Equal(587, options.Port);
        Assert.Equal("someone@gmail.com", options.UserName);
        Assert.Equal("abcd efgh ijkl mnop", options.Password);
        Assert.Equal("someone@gmail.com", options.FromEmail);
        Assert.Equal("MarketFlow", options.FromName);
    }
}
