using AwesomeAssertions;
using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Enums;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Application.Models;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Data;
using MarketFlow.Infrastructure.Services.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace MarketFlow.UnitTests;

public class AuthServiceTests
{
    private const string Email = "test@example.com";
    private const string CorrectPassword = "P@ssw0rd1!";

    private readonly UserManager<User> _userManager = UserManagerSubstitute.Create();
    private readonly IPendingRegistrationService _pending = Substitute.For<IPendingRegistrationService>();
    private readonly IJwtService _jwt = Substitute.For<IJwtService>();
    private readonly IRefreshTokenService _refresh = Substitute.For<IRefreshTokenService>();
    private readonly User _user = new()
    {
        Id = "user-1",
        UserName = "testuser",
        Email = Email,
        DisplayName = "Test User",
        EmailConfirmed = true
    };

    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns(_user);
        _userManager.FindByIdAsync(Arg.Any<string>()).Returns(_user);
        _userManager.FindByIdAsync("missing").Returns((User?)null);
        // Specific setups registered after catch-alls override them (NSubstitute uses the last matching setup).
        _userManager.CheckPasswordAsync(_user, Arg.Any<string>()).Returns(false);
        _userManager.CheckPasswordAsync(_user, CorrectPassword).Returns(true);
        _userManager.GetRolesAsync(_user).Returns(new List<string> { "Customer" });

        _jwt.GenerateAccessTokenAsync("user-1", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new AccessTokenResultDto
            {
                Token = "access-token",
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(15)
            });

        _refresh.CreateAsync(Arg.Any<CreateRefreshTokenDto>(), Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenResultDto
            {
                Token = "refresh-token",
                ExpiresAtUtc = DateTime.UtcNow.AddDays(30)
            });


        _authService = new AuthService(
            _userManager, _pending, _jwt, _refresh, null!, NullLogger<AuthService>.Instance);
    }

    private static LoginRequestDto Login(string email = Email, string password = CorrectPassword, string deviceId = "dev-1")
    {
        return new LoginRequestDto { Email = email, Password = password, DeviceId = deviceId, DeviceName = "Phone" };
    }

    [Fact]
    public async Task Login_unknown_email_returns_unauthorized_and_issues_no_tokens()
    {
        _userManager.FindByEmailAsync("ghost@example.com").Returns((User?)null);

        var result = await _authService.LoginAsync(Login(email: "ghost@example.com"), TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
        result.Data.Should().BeNull();
        await _jwt.DidNotReceive().GenerateAccessTokenAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await _refresh.DidNotReceive().CreateAsync(Arg.Any<CreateRefreshTokenDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_unverified_email_returns_forbidden()
    {
        _user.EmailConfirmed = false;

        var result = await _authService.LoginAsync(Login(), TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Forbidden);
        await _jwt.DidNotReceive().GenerateAccessTokenAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await _refresh.DidNotReceive().CreateAsync(Arg.Any<CreateRefreshTokenDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_wrong_password_returns_unauthorized()
    {
        var result = await _authService.LoginAsync(Login(password: "WrongPass1!"), TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
        await _jwt.DidNotReceive().GenerateAccessTokenAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await _refresh.DidNotReceive().CreateAsync(Arg.Any<CreateRefreshTokenDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_success_returns_tokens_roles_and_profile()
    {
        var result = await _authService.LoginAsync(Login(), TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.AccessToken.Should().Be("access-token");
        result.Data.RefreshToken.Should().Be("refresh-token");
        result.Data.UserId.Should().Be("user-1");
        result.Data.DisplayName.Should().Be("Test User");
        result.Data.Roles.Should().ContainSingle().Which.Should().Be("Customer");

        await _jwt.Received(1).GenerateAccessTokenAsync("user-1", "dev-1", Arg.Any<CancellationToken>());
        await _refresh.Received(1).CreateAsync(
            Arg.Is<CreateRefreshTokenDto>(d =>
                d.UserId == "user-1" && d.DeviceId == "dev-1" && d.DeviceName == "Phone"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_without_device_falls_back_to_default_device()
    {
        await _authService.LoginAsync(Login(deviceId: string.Empty), TestContext.Current.CancellationToken);

        await _refresh.Received(1).CreateAsync(
            Arg.Is<CreateRefreshTokenDto>(d => d.DeviceId == "default"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_whitespace_token_returns_unauthorized_without_rotation()
    {
        var request = new RefreshAccessTokenResponseDto { RefreshToken = " " };

        var result = await _authService.RefreshAcescTokenAsync(request, TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
        await _refresh.DidNotReceive().RotateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_rotated_returns_new_token_pair()
    {
        _refresh.RotateAsync("valid-refresh", Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenRotationResultDto
            {
                Status = RefreshTokenRotationStatus.Rotated,
                UserId = "user-1",
                DeviceId = "dev-1",
                NewToken = new RefreshTokenResultDto
                {
                    Token = "refresh-2",
                    ExpiresAtUtc = DateTime.UtcNow.AddDays(30)
                }
            });

        var request = new RefreshAccessTokenResponseDto { RefreshToken = "valid-refresh" };
        var result = await _authService.RefreshAcescTokenAsync(request, TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        result.Data.Should().NotBeNull();
        result.Data!.AccessToken.Should().Be("access-token");
        result.Data.RefreshToken.Should().Be("refresh-2");
        await _jwt.Received(1).GenerateAccessTokenAsync("user-1", "dev-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_reused_token_returns_unauthorized_without_access_token()
    {
        _refresh.RotateAsync("stolen-refresh", Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenRotationResultDto
            {
                Status = RefreshTokenRotationStatus.Reused,
                UserId = "user-1",
                DeviceId = "dev-1"
            });

        var request = new RefreshAccessTokenResponseDto { RefreshToken = "stolen-refresh" };
        var result = await _authService.RefreshAcescTokenAsync(request, TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
        result.Message.Should().Contain("reuse");
        await _jwt.DidNotReceive().GenerateAccessTokenAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_invalid_token_returns_unauthorized()
    {
        _refresh.RotateAsync("garbage", Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenRotationResultDto { Status = RefreshTokenRotationStatus.Invalid });

        var request = new RefreshAccessTokenResponseDto { RefreshToken = "garbage" };
        var result = await _authService.RefreshAcescTokenAsync(request, TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
    }

    [Fact]
    public async Task Logout_revokes_presented_refresh_token()
    {
        _refresh.RevokeByTokenAsync("refresh-token", Arg.Any<CancellationToken>()).Returns(true);

        var result = await _authService.LogoutAsync(
            new LogoutRequestDto { RefreshToken = "refresh-token" },
            TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        await _refresh.Received(1).RevokeByTokenAsync("refresh-token", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAllSessions_unknown_user_returns_not_found()
    {
        var result = await _authService.RevokeAllSessionsAsync("missing", TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.NotFound);
        await _refresh.DidNotReceive().RevokeAllAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeAllSessions_existing_user_revokes_all()
    {
        var result = await _authService.RevokeAllSessionsAsync("user-1", TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        await _refresh.Received(1).RevokeAllAsync("user-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAccount_unknown_user_returns_not_found()
    {
        var result = await _authService.DeleteAccountAsync(
            "missing", new DeleteAccountRequestDto { Password = CorrectPassword }, TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.NotFound);
    }

    [Fact]
    public async Task DeleteAccount_wrong_password_returns_unauthorized_and_keeps_sessions()
    {
        var result = await _authService.DeleteAccountAsync(
            "user-1", new DeleteAccountRequestDto { Password = "WrongPass1!" }, TestContext.Current.CancellationToken);

        result.Success.Should().BeFalse();
        result.ErrorType.Should().Be(ApiErrorType.Unauthorized);
        await _refresh.DidNotReceive().RevokeAllAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Logout_unknown_token_still_succeeds()
    {
        _refresh.RevokeByTokenAsync("unknown-token", Arg.Any<CancellationToken>()).Returns(false);

        var result = await _authService.LogoutAsync(
            new LogoutRequestDto { RefreshToken = "unknown-token" },
            TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAccount_correct_password_revokes_sessions_and_deletes_user()
    {
        var options = new DbContextOptionsBuilder<StoreContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new StoreContext(options);
        var authService = new AuthService(
            _userManager, _pending, _jwt, _refresh, context, NullLogger<AuthService>.Instance);
        _userManager.DeleteAsync(_user).Returns(IdentityResult.Success);
        _userManager.ClearReceivedCalls();

        var result = await authService.DeleteAccountAsync(
            "user-1", new DeleteAccountRequestDto { Password = CorrectPassword }, TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        await _refresh.Received(1).RevokeAllAsync("user-1", Arg.Any<CancellationToken>());
        await _userManager.Received(1).DeleteAsync(_user);
    }

    [Fact]
    public async Task Login_wrong_password_logs_warning_without_password()
    {
        var logger = new CapturingLogger<AuthService>();
        var authService = new AuthService(
            _userManager, _pending, _jwt, _refresh, null!, logger);

        await authService.LoginAsync(Login(password: "WrongPass1!"), TestContext.Current.CancellationToken);

        logger.Messages.Should().Contain(m => m.Contains("Failed login attempt"));
        logger.Messages.Should().NotContain(m => m.Contains("WrongPass1!"));
    }

    [Fact]
    public async Task SendOtp_delegates_to_pending_resend()
    {
        _pending.ResendOtpAsync(Arg.Any<ResendEmailOtpRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(MarketFlow.Application.Models.ApiResponse<RegisterResponseDto>.Ok(new RegisterResponseDto { Email = Email }));

        var result = await _authService.SendOtpAsync(
            new SendOtpRequestDto { Email = Email }, TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        await _pending.Received(1).ResendOtpAsync(
            Arg.Is<ResendEmailOtpRequestDto>(r => r.Email == Email),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyEmail_delegates_to_pending_verification()
    {
        _pending.VerifyEmailAsync(Arg.Any<VerifyEmailOtpRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(MarketFlow.Application.Models.ApiResponse.Ok());

        var result = await _authService.VerifyEmailAsyc(
            new VerifyEmailOtpRequestDto { Email = Email, Otp = "123456" },
            TestContext.Current.CancellationToken);

        result.Success.Should().BeTrue();
        await _pending.Received(1).VerifyEmailAsync(
            Arg.Is<VerifyEmailOtpRequestDto>(r => r.Email == Email && r.Otp == "123456"),
            Arg.Any<CancellationToken>());
    }
}
