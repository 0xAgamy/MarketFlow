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
/// End-to-end auth flows against a real SQL Server (Testcontainers) using the
/// production DI composition (<c>AddInfrastructure</c>) with a fake email service
/// capturing outgoing OTP/reset codes. One container per test (fresh database).
/// </summary>
public class AuthFlowIntegrationTests : IAsyncLifetime
{
    private const string Password = "P@ssw0rd1!";
    private const string NewPassword = "P@ssw0rd2!";

    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .WithPassword("Your_strong_password_123")
        .Build();

    private readonly List<(string To, string Subject, string Body)> _sentEmails = [];
    private ServiceProvider _provider = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync(TestContext.Current.CancellationToken);

        var connectionString = Regex.Replace(
            _container.GetConnectionString(),
            "Database=[^;]+",
            "Database=MarketFlowIntegration",
            RegexOptions.IgnoreCase);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString,
                ["Authentication:Jwt:SigningKey"] = "integration-test-signing-key-32-or-more-chars",
                ["Authentication:Jwt:Issuer"] = "MarketFlow",
                ["Authentication:Jwt:Audience"] = "MarketFlow.Client",
                ["Email:Host"] = "localhost",
                ["Email:Port"] = "1025",
                ["Email:Username"] = "test",
                ["Email:Password"] = "test",
                ["Email:FromEmail"] = "from@example.com",
                ["Email:FromName"] = "MarketFlow"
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
        await _provider.DisposeAsync();
        await _container.DisposeAsync();
    }

    [Fact]
    public async Task Full_auth_flow_register_verify_login_refresh_reset_and_delete()
    {
        var email = "flow@example.com";
        var ct = TestContext.Current.CancellationToken;
        using var scope = _provider.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var passwords = scope.ServiceProvider.GetRequiredService<IPasswordService>();

        var register = await auth.RegisterAsync(
            new RegisterRequestDto { UserName = "Flow User", Email = email, Password = Password, ConfirmPassword = Password }, ct);
        register.Success.Should().BeTrue(register.Message);

        var code = ExtractCode(email, "Verify your email");
        var wrongCode = code == "000000" ? "111111" : "000000";

        var wrongVerify = await auth.VerifyEmailAsyc(
            new VerifyEmailOtpRequestDto { Email = email, Otp = wrongCode }, ct);
        wrongVerify.Success.Should().BeFalse();

        var verify = await auth.VerifyEmailAsyc(
            new VerifyEmailOtpRequestDto { Email = email, Otp = code }, ct);
        verify.Success.Should().BeTrue(verify.Message);

        var wrongLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = "WrongPass1!", DeviceId = "dev-1" }, ct);
        wrongLogin.Success.Should().BeFalse();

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
        refreshed.Data!.RefreshToken.Should().NotBe(refreshToken);

        var reused = await auth.RefreshAcescTokenAsync(
            new RefreshAccessTokenResponseDto { RefreshToken = refreshToken }, ct);
        reused.Success.Should().BeFalse();
        reused.ErrorType.Should().Be(ApiErrorType.Unauthorized);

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

        var reset = await passwords.ResetPasswordAsync(
            new ResetPasswordRequestDto { Email = email, Code = resetCode, NewPassword = NewPassword, ConfirmPassword = NewPassword }, ct);
        reset.Success.Should().BeTrue(reset.Message);

        var oldPasswordLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = Password, DeviceId = "dev-1" }, ct);
        oldPasswordLogin.Success.Should().BeFalse();

        var newLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = NewPassword, DeviceId = "dev-1" }, ct);
        newLogin.Success.Should().BeTrue(newLogin.Message);
        newLogin.Data!.UserId.Should().Be(userId);

        var wrongDelete = await auth.DeleteAccountAsync(
            userId, new DeleteAccountRequestDto { Password = Password }, ct);
        wrongDelete.Success.Should().BeFalse();

        var deleted = await auth.DeleteAccountAsync(
            userId, new DeleteAccountRequestDto { Password = NewPassword }, ct);
        deleted.Success.Should().BeTrue(deleted.Message);

        var afterDeleteLogin = await auth.LoginAsync(
            new LoginRequestDto { Email = email, Password = NewPassword, DeviceId = "dev-1" }, ct);
        afterDeleteLogin.Success.Should().BeFalse();
    }

    [Fact]
    public async Task Register_existing_verified_email_returns_conflict()
    {
        var email = "duplicate@example.com";
        var ct = TestContext.Current.CancellationToken;
        using var scope = _provider.CreateScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();

        await RegisterAndVerifyAsync(auth, email, ct);

        var duplicate = await auth.RegisterAsync(
            new RegisterRequestDto { UserName = "Flow User", Email = email, Password = Password, ConfirmPassword = Password }, ct);

        duplicate.Success.Should().BeFalse();
        duplicate.ErrorType.Should().Be(ApiErrorType.Conflict);
    }

    private async Task RegisterAndVerifyAsync(IAuthService auth, string email, CancellationToken cancellationToken)
    {
        var register = await auth.RegisterAsync(
            new RegisterRequestDto { UserName = "Flow User", Email = email, Password = Password, ConfirmPassword = Password },
            cancellationToken);
        register.Success.Should().BeTrue(register.Message);

        var code = ExtractCode(email, "Verify your email");
        var verify = await auth.VerifyEmailAsyc(
            new VerifyEmailOtpRequestDto { Email = email, Otp = code }, cancellationToken);
        verify.Success.Should().BeTrue(verify.Message);
    }

    private string ExtractCode(string email, string subjectPart)
    {
        var mail = _sentEmails.LastOrDefault(m =>
            m.To == email && m.Subject.Contains(subjectPart, StringComparison.OrdinalIgnoreCase));
        mail.To.Should().NotBeNull($"an email with subject containing '{subjectPart}' should have been sent to {email}");

        var match = Regex.Match(mail.Body, @"\b\d{6}\b");
        match.Success.Should().BeTrue($"email body should contain a 6-digit code, was: {mail.Body}");
        return match.Value;
    }
}
