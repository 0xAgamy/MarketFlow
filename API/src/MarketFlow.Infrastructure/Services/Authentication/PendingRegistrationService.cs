using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Application.Interfaces.Email;
using MarketFlow.Application.Models;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Data;
using MarketFlow.Infrastructure.Options;
using MarketFlow.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketFlow.Infrastructure.Services.Authentication;

public class PendingRegistrationService(
    StoreContext context,
    UserManager<User> userManager,
    IOtpService otpService,
    IOptions<AuthenticationOptions> options,
    TimeProvider timeProvider,
    IEmailService emailService,
    ILogger<PendingRegistrationService> logger) : IPendingRegistrationService
{
    private readonly PasswordHasher<User> _passwordHasher = new();

    public async Task<ApiResponse<RegisterResponseDto>> RegisterAsync(
        RegisterRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.register");

        if (!string.Equals(request.Password, request.ConfirmPassword, StringComparison.Ordinal))
        {
            activity.SetOutcome("validation_error");
            return ApiResponse<RegisterResponseDto>.Fail(
                "Passwords do not match.",
                ApiErrorType.Validation,
                new Dictionary<string, string[]> { ["ConfirmPassword"] = ["Passwords do not match."] });
        }

        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
        {
            activity.SetOutcome("validation_error");
            return ApiResponse<RegisterResponseDto>.Fail(
                "A valid email is required.",
                ApiErrorType.Validation,
                new Dictionary<string, string[]> { ["Email"] = ["A valid email is required."] });
        }

        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
        {
            activity.SetOutcome("validation_error");
            return ApiResponse<RegisterResponseDto>.Fail(
                "Password must be at least 6 characters.",
                ApiErrorType.Validation,
                new Dictionary<string, string[]> { ["Password"] = ["Password must be at least 6 characters."] });
        }

        var email = request.Email.Trim();
        var normalizedEmail = NormalizeEmail(email);

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            logger.LogWarning("Registration attempted for existing account {Email}", email);
            activity.SetOutcome("conflict");
            return ApiResponse<RegisterResponseDto>.Fail(
                "An account with this email already exists.",
                ApiErrorType.Conflict);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var otp = otpService.GenerateOtp();

        var existing = await context.PendingRegistrations
            .FirstOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, cancellationToken);
        if (existing is not null)
            context.PendingRegistrations.Remove(existing);

        var pending = new PendingRegisteration
        {
            Id = Guid.NewGuid(),
            FullName = request.UserName,
            Email = email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.HashPassword(
                new User { UserName = request.UserName, Email = email },
                request.Password),
            OtpHash = otpService.HashOtp(otp),
            OtpExpiresAtUtc = now.AddMinutes(options.Value.OtpValidMinutes),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(options.Value.PendingRegistrationValidMinutes),
            LastOtpSentAtUtc = now,
            OtpAttempts = 0,
            ResendCount = 0
        };

        context.PendingRegistrations.Add(pending);
        await context.SaveChangesAsync(cancellationToken);

        await DispatchOtpAsync(email, otp, cancellationToken);
        logger.LogInformation("Registration started for {Email}; verification code sent", email);
        activity.SetOutcome("started");

        return ApiResponse<RegisterResponseDto>.Ok(
            ToResponse(pending, now),
            "Registration started. Check your email for the verification code.");
    }

    public async Task<ApiResponse> VerifyEmailAsync(
        VerifyEmailOtpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.verify_email");

        var normalizedEmail = NormalizeEmail(request.Email);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var pending = await context.PendingRegistrations
            .FirstOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, cancellationToken);
        if (pending is null)
        {
            activity.SetOutcome("not_found");
            return ApiResponse.Fail("No pending registration found for this email.", ApiErrorType.NotFound);
        }

        if (now >= pending.OtpExpiresAtUtc || now >= pending.ExpiresAtUtc)
        {
            activity.SetOutcome("expired");
            return ApiResponse.Fail("Verification code expired. Request a new code.", ApiErrorType.Validation);
        }

        if (pending.OtpAttempts >= options.Value.MaxOtpAttempts)
        {
            activity.SetOutcome("too_many_attempts");
            return ApiResponse.Fail("Too many attempts. Request a new code.", ApiErrorType.TooManyRequest);
        }

        if (!otpService.VerifyOtp(request.Otp, pending.OtpHash))
        {
            pending.OtpAttempts++;
            logger.LogWarning("Invalid verification OTP attempt {Attempts} for {Email}", pending.OtpAttempts, pending.Email);
            activity.SetOutcome("invalid_code");
            await context.SaveChangesAsync(cancellationToken);
            return ApiResponse.Fail("Invalid verification code.", ApiErrorType.Unauthorized);
        }

        var email = pending.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            context.PendingRegistrations.Remove(pending);
            await context.SaveChangesAsync(cancellationToken);
            activity.SetOutcome("conflict");
            return ApiResponse.Fail("An account with this email already exists.", ApiErrorType.Conflict);
        }

        var user = new User
        {
            // FullName may contain spaces etc. and is not a valid Identity user name;
            // the email is unique and always valid as a user name. FullName stays as DisplayName.
            UserName = email,
            Email = email,
            DisplayName = pending.FullName,
            CreatedAt = now,
            EmailConfirmed = true,
            PasswordHash = pending.PasswordHash
        };

        var result = await userManager.CreateAsync(user);
        if (!result.Succeeded)
        {
            activity.SetOutcome("creation_failed");
            return ApiResponse.Fail(
                "Could not create the account.",
                ApiErrorType.Validation,
                result.Errors
                    .GroupBy(e => e.Code)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        }

        context.PendingRegistrations.Remove(pending);
        await context.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Account created for {Email} (user {UserId})", email, user.Id);
        activity.SetUserId(user.Id);
        activity.SetOutcome("created");
        return ApiResponse.Ok("Email verified. Registration completed.");
    }

    public async Task<ApiResponse<RegisterResponseDto>> ResendOtpAsync(
        ResendEmailOtpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.resend_otp");

        var normalizedEmail = NormalizeEmail(request.Email);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var pending = await context.PendingRegistrations
            .FirstOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, cancellationToken);
        if (pending is null)
        {
            activity.SetOutcome("not_found");
            return ApiResponse<RegisterResponseDto>.Fail(
                "No pending registration found for this email.",
                ApiErrorType.NotFound);
        }

        if (now >= pending.ExpiresAtUtc)
        {
            context.PendingRegistrations.Remove(pending);
            await context.SaveChangesAsync(cancellationToken);
            activity.SetOutcome("expired");
            return ApiResponse<RegisterResponseDto>.Fail(
                "Registration expired. Please register again.",
                ApiErrorType.Validation);
        }

        if (pending.LastOtpSentAtUtc is { } lastSent
            && now - lastSent < TimeSpan.FromSeconds(options.Value.ResendCooldownSeconds))
        {
            activity.SetOutcome("cooldown");
            return ApiResponse<RegisterResponseDto>.Fail(
                "Please wait before requesting another code.",
                ApiErrorType.TooManyRequest);
        }

        if (pending.ResendCount >= options.Value.MaxResendCount)
        {
            activity.SetOutcome("too_many_resends");
            return ApiResponse<RegisterResponseDto>.Fail(
                "Too many codes requested. Please register again later.",
                ApiErrorType.TooManyRequest);
        }

        var otp = otpService.GenerateOtp();
        pending.OtpHash = otpService.HashOtp(otp);
        pending.OtpExpiresAtUtc = now.AddMinutes(options.Value.OtpValidMinutes);
        pending.LastOtpSentAtUtc = now;
        pending.OtpAttempts = 0;
        pending.ResendCount++;

        await context.SaveChangesAsync(cancellationToken);
        await DispatchOtpAsync(pending.Email, otp, cancellationToken);
        logger.LogInformation("Verification code resent to {Email} (resend count {ResendCount})", pending.Email, pending.ResendCount);
        activity.SetOutcome("sent");

        return ApiResponse<RegisterResponseDto>.Ok(
            ToResponse(pending, now),
            "Verification code resent.");
    }

    private RegisterResponseDto ToResponse(PendingRegisteration pending, DateTime now)
    {
        return new RegisterResponseDto
        {
            Email = pending.Email,
            OtpExpiresAtUtc = pending.OtpExpiresAtUtc,
            ResendAvailableAtUtc = now.AddSeconds(options.Value.ResendCooldownSeconds)
        };
    }

    private async Task DispatchOtpAsync(string email, string otp, CancellationToken cancellationToken)
    {
        var subject = "Verify your email — MarketFlow";
        var body = $"Your verification code is {otp}. " +
            $"It expires in {options.Value.OtpValidMinutes} minutes. " +
            "If you did not request this, ignore this email.";

        await emailService.SendEmailAsync(email, subject, body, cancellationToken);
    }

    private static string NormalizeEmail(string email)
    {
        return email.Trim().ToUpperInvariant();
    }
}
