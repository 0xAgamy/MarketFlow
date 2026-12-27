using FluentAssertions;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Options;
using MarketFlow.Infrastructure.Services.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace MarketFlow.UnitTests;

public class JwtServiceTests
{
    private static JwtService CreateService(UserManager<User> userManager, string signingKey = "test-signing-key-at-least-32-characters")
    {
        var options = Options.Create(new AuthenticationOptions
        {
            Jwt = new JwtOptions
            {
                Issuer = "MarketFlow",
                Audience = "MarketFlow.Client",
                SigningKey = signingKey,
                ExpiryMinutes = 15
            }
        });

        return new JwtService(userManager, options, TimeProvider.System, NullLogger<JwtService>.Instance);
    }

    [Fact]
    public void Constructor_throws_for_short_signing_key()
    {
        var userManager = UserManagerSubstitute.Create();

        var act = () => CreateService(userManager, signingKey: "short");

        act.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("SigningKey");
    }

    [Fact]
    public async Task GenerateAccessToken_unknown_user_returns_empty_token()
    {
        var userManager = UserManagerSubstitute.Create();
        userManager.FindByIdAsync("missing").Returns((User?)null);
        var service = CreateService(userManager);

        var result = await service.GenerateAccessTokenAsync("missing", "dev-1", TestContext.Current.CancellationToken);

        result.Token.Should().BeEmpty();
        result.ExpiresAtUtc.Should().Be(DateTime.MinValue);
    }

    [Fact]
    public async Task GenerateAccessToken_known_user_returns_jwt_with_expiry()
    {
        var user = new User { Id = "user-1", UserName = "testuser", Email = "test@example.com" };
        var userManager = UserManagerSubstitute.Create();
        userManager.FindByIdAsync("user-1").Returns(user);
        userManager.GetRolesAsync(user).Returns(new List<string> { "Customer" });
        var service = CreateService(userManager);

        var result = await service.GenerateAccessTokenAsync("user-1", "dev-1", TestContext.Current.CancellationToken);

        result.Token.Should().NotBeEmpty();
        result.Token.Split('.').Should().HaveCount(3);
        result.ExpiresAtUtc.Should().BeAfter(DateTime.UtcNow);
        result.ExpiresAtUtc.Should().BeBefore(DateTime.UtcNow.AddMinutes(16));
    }
}
