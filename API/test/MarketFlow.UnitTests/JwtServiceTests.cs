using System.Text;
using AwesomeAssertions;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Options;
using MarketFlow.Infrastructure.Services.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;

namespace MarketFlow.UnitTests;

public class JwtServiceTests
{
    private const string SigningKey = "test-signing-key-at-least-32-characters";

    private static JwtService CreateService(
        UserManager<User> userManager,
        string signingKey = SigningKey,
        TimeProvider? timeProvider = null)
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

        return new JwtService(
            userManager, options, timeProvider ?? TimeProvider.System, NullLogger<JwtService>.Instance);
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
    public async Task GenerateAccessToken_known_user_returns_valid_jwt_with_expected_claims_and_expiry()
    {
        var now = DateTimeOffset.UtcNow;
        var timeProvider = new FakeTimeProvider(now);
        var user = new User { Id = "user-1", UserName = "testuser", Email = "test@example.com" };
        var userManager = UserManagerSubstitute.Create();
        userManager.FindByIdAsync("user-1").Returns(user);
        userManager.GetRolesAsync(user).Returns(new List<string> { "Customer" });
        var service = CreateService(userManager, timeProvider: timeProvider);

        var result = await service.GenerateAccessTokenAsync("user-1", "dev-1", TestContext.Current.CancellationToken);

        result.ExpiresAtUtc.Should().Be(now.UtcDateTime.AddMinutes(15));

        // Validate exactly like the API does (Program.cs TokenValidationParameters).
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(
            result.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ValidIssuer = "MarketFlow",
                ValidAudience = "MarketFlow.Client",
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                ClockSkew = TimeSpan.FromMinutes(1)
            });

        validation.IsValid.Should().BeTrue($"token should validate: {validation.Exception?.Message}");
        validation.ClaimsIdentity.FindFirst("sub")?.Value.Should().Be("user-1");
        validation.ClaimsIdentity.FindFirst("device_id")?.Value.Should().Be("dev-1");
        validation.ClaimsIdentity.FindAll(System.Security.Claims.ClaimTypes.Role)
            .Select(c => c.Value).Should().ContainSingle().Which.Should().Be("Customer");
    }
}
