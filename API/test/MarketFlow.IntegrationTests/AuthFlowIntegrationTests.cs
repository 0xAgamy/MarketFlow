using System.Text.RegularExpressions;
using AwesomeAssertions;
using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Application.Interfaces.Email;
using MarketFlow.Application.Models;
using MarketFlow.Infrastructure;
using MarketFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Testcontainers.MsSql;

namespace MarketFlow.IntegrationTests;

/// <summary>
/// End-to-end auth flows against a real SQL Server (shared Testcontainers
/// container, fresh database per test) using the production DI composition
/// (<c>AddInfrastructure</c>) with a fake email service capturing OTP/reset codes.
/// Requires Docker; skips cleanly when unavailable.
/// </summary>
[Trait("Category", "Integration")]
[Collection("SqlServer")]
public class AuthFlowIntegrationTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const string Password = "P@ssw0rd1!";
    private const string NewPassword = "P@ssw0rd2!";

    private readonly List<(string To, string Subject, string Body)> _sentEmails = [];
    private ServiceProvider? _provider;

    public async ValueTask InitializeAsync()
    {
        if (!fixture.IsAvailable)
            Assert.Skip("Docker is not available; integration tests require a Docker daemon.");

        var connectionString = fixture.GetDatabaseConnectionString(
            $"MarketFlowIntegration_{Guid.NewGuid():N}");

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["Authentication:Jwt:SigningKey"] = $"integration-{Guid.NewGuid():N}-signing-key",
                ["Authentication:Jwt:Issuer"] = "MarketFlow",
                ["Authentication:Jwt:Audience"] = "MarketFlow.Client",
                // Pin the auth defaults this flow depends on (instead of silently
                // inheriting production defaults that may change).
                ["Authentication:RefreshTokenDays"] = "30",
                ["Authentication:OtpValidMinutes"] = "10",
                ["Authentication:PendingRegistrationValidMinutes"] = "30",
                ["Authentication:PasswordResetValidMinutes"] = "15",
                ["Authentication:ResendCooldownSeconds"] = "30",
                ["Authentication:MaxOtpAttempts"] = "5",
                ["Authentication:MaxResendCount"] = "5"
                // No Email:* section: IEmailService is replaced below, so the
                // SMTP implementation is never constructed in these tests.
            })
            .Build();

        var email = Substitute.For<IEmailService>();
        email.When(e => e.SendEmailAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()))
            .Do(ci => _sentEmails.Add((ci.ArgAt<string>(0), ci.ArgAt<string>(1), ci.ArgAt<string>(2))));

        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddInfrastructure(configuration);
        services.AddScoped<IEmailService>(_ => email);
        _provider = services.BuildServiceProvider();

        await using var scope = _provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<StoreContext>();
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider is null)
            return;

        try
        {
            await using var scope = _provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<StoreContext>();
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            // Best-effort database cleanup; the shared container disposal removes everything anyway.
        }
        finally
        {
            await _provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task Full_auth_flow_register_verify_login_refresh_reset_and_delete()
    {
        var email = "flow@example.com";
        var ct = TestContext.Current.CancellationToken;
        using var scope = _provider!.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();

        var code = await RegisterAsync(auth, email, Password, ct);
        var wrongCode = code == "000000" ? "111111" : "000000";

        var wrongVerify = await VerifyAsync(auth, email, wrongCode, ct);
        wrongVerify.Success.Should().BeFalse();
        wrongVerify.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        var verify = await VerifyAsync(auth, email, code, ct);
        verify.Success.Should().BeTrue(verify.Message);

        var wrongLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = "WrongPass1!", DeviceId = "dev-1" }, ct);
        wrongLogin.Success.Should().BeFalse();
        wrongLogin.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        var login = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = Password, DeviceId = "dev-1" }, ct);
        login.Success.Should().BeTrue(login.Message);
        login.Data!.AccessToken.Should().NotBeEmpty();
        var refreshToken = login.Data.RefreshToken;
        refreshToken.Should().NotBeEmpty();
        var userId = login.Data.UserId;

        var refreshed = await auth.RefreshAcescTokenAsync(
            new RefreshAccessTokenResponseDto { RefreshToken = refreshToken }, ct);
        refreshed.Success.Should().BeTrue(refreshed.Message);
        refreshed.Data!.AccessToken.Should().NotBeEmpty();
        refreshed.Data.RefreshToken.Should().NotBe(refreshToken);
        var rotatedRefreshToken = refreshed.Data.RefreshToken;

        var reused = await auth.RefreshAcescTokenAsync(
            new RefreshAccessTokenResponseDto { RefreshToken = refreshToken }, ct);
        reused.Success.Should().BeFalse();
        reused.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        // Reuse detection must revoke every session, including the replacement token.
        var afterReuse = await auth.RefreshAcescTokenAsync(
            new RefreshAccessTokenResponseDto { RefreshToken = rotatedRefreshToken }, ct);
        afterReuse.Success.Should().BeFalse();
        afterReuse.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        // Reuse revokes every session: log in again to continue the flow.
        var relogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = Password, DeviceId = "dev-1" }, ct);
        relogin.Success.Should().BeTrue(relogin.Message);

        var forgot = await passwords.RequestResetAsync(new ForgotPasswordRequestDto { Email = email }, ct);
        forgot.Success.Should().BeTrue(forgot.Message);

        var resetCode = ExtractCode(email, "Reset your password");
        var wrongResetCode = resetCode == "000000" ? "111111" : "000000";

        var wrongReset = await passwords.ResetPasswordAsync(
            new ResetPasswordRequestDto { Email = email, Code = wrongResetCode, NewPassword = NewPassword, ConfirmPassword = NewPassword }, ct);
        wrongReset.Success.Should().BeFalse();
        wrongReset.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        var reset = await passwords.ResetPasswordAsync(
            new ResetPasswordRequestDto { Email = email, Code = resetCode, NewPassword = NewPassword, ConfirmPassword = NewPassword }, ct);
        reset.Success.Should().BeTrue(reset.Message);

        var oldPasswordLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = Password, DeviceId = "dev-1" }, ct);
        oldPasswordLogin.Success.Should().BeFalse();
        oldPasswordLogin.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        var newLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = NewPassword, DeviceId = "dev-1" }, ct);
        newLogin.Success.Should().BeTrue(newLogin.Message);
        newLogin.Data!.UserId.Should().Be(userId);

        var wrongDelete = await auth.DeleteAccountAsync(
            userId, new DeleteAccountRequestDto { Password = Password }, ct);
        wrongDelete.Success.Should().BeFalse();
        wrongDelete.ErrorType.Should().Be(ApiErrorType.Unauthorized);

        var deleted = await auth.DeleteAccountAsync(
            userId, new DeleteAccountRequestDto { Password = NewPassword }, ct);
        deleted.Success.Should().BeTrue(deleted.Message);

        var afterDeleteLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = NewPassword, DeviceId = "dev-1" }, ct);
        afterDeleteLogin.Success.Should().BeFalse();
        afterDeleteLogin.ErrorType.Should().Be(ApiErrorType.Unauthorized);
    }

    [Fact]
    public async Task Register_existing_verified_email_returns_conflict()
    {
        var email = "duplicate@example.com";
        var ct = TestContext.Current.CancellationToken;
        using var scope = _provider!.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        await RegisterAndVerifyAsync(auth, email, Password, ct);

        // Different password on the duplicate attempt: a silent overwrite would
        // change the stored password and fail the original-password login below.
        var duplicate = await auth.RegisterAsync(
            new RegisterRequestDto { UserName = "Flow User", Email = email, Password = NewPassword, ConfirmPassword = NewPassword }, ct);

        duplicate.Success.Should().BeFalse();
        duplicate.ErrorType.Should().Be(ApiErrorType.Conflict);

        var login = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = Password, DeviceId = "dev-1" }, ct);
        login.Success.Should().BeTrue(login.Message);
    }

    private async Task<string> RegisterAsync(
        IAuthService auth, string email, string password, CancellationToken cancellationToken)
    {
        var register = await auth.RegisterAsync(
            new RegisterRequestDto { UserName = "Flow User", Email = email, Password = password, ConfirmPassword = password },
            cancellationToken);
        register.Success.Should().BeTrue(register.Message);

        return ExtractCode(email, "Verify your email");
    }

    private static Task<ApiResponse> VerifyAsync(
        IAuthService auth, string email, string otp, CancellationToken cancellationToken)
    {
        return auth.VerifyEmailAsyc(
            new VerifyEmailOtpRequestDto { Email = email, Otp = otp }, cancellationToken);
    }

    private async Task RegisterAndVerifyAsync(
        IAuthService auth, string email, string password, CancellationToken cancellationToken)
    {
        var code = await RegisterAsync(auth, email, password, cancellationToken);
        var verify = await VerifyAsync(auth, email, code, cancellationToken);
        verify.Success.Should().BeTrue(verify.Message);
    }

    private string ExtractCode(string email, string subjectPart)
    {
        var matches = _sentEmails
            .Where(m => m.To == email && m.Subject.Contains(subjectPart, StringComparison.OrdinalIgnoreCase))
            .ToList();
        matches.Should().ContainSingle($"exactly one '{subjectPart}' email should be sent to {email}");

        var match = Regex.Match(matches[0].Body, @"code is (\d{6})");
        match.Success.Should().BeTrue($"email body should contain 'code is NNNNNN', was: {matches[0].Body}");
        return match.Groups[1].Value;
    }
}
