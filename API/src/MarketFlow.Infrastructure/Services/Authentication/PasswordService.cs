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

public class PasswordService(
    StoreContext context,
    UserManager<User> userManager,
    IOtpService otpService,
    IOptions<AuthenticationOptions> options,
    TimeProvider timeProvider,
    IEmailService emailService,
    ILogger<PasswordService> logger) : IPasswordService
{
    private const string GenericResetMessage =
        "If an account exists for this email, a password reset code has been sent.";

    public async Task<ApiResponse> RequestResetAsync(
        ForgotPasswordRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.request_reset");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user?.Email is null)
        {
            // Same response either way: do not reveal whether the account exists.
            logger.LogDebug("Password reset requested for unknown email {Email}", request.Email);
            activity.SetOutcome("unknown_email");
            return ApiResponse.Ok(GenericResetMessage);
        }

        var normalizedEmail = NormalizeEmail(user.Email);
        var existing = await context.PasswordResets
            .Where(x => x.NormalizedEmail == normalizedEmail)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null
            && existing.UsedAtUtc is null
            && existing.ExpiresAtUtc > now
            && existing.LastCodeSentAtUtc is { } lastSent
            && now - lastSent < TimeSpan.FromSeconds(options.Value.ResendCooldownSeconds))
        {
            activity.SetOutcome("cooldown_skipped");
            return ApiResponse.Ok(GenericResetMessage);
        }

        var code = otpService.GenerateOtp();
        var codeHash = otpService.HashOtp(code);

        if (existing is null)
        {
            context.PasswordResets.Add(new PasswordReset
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Email = user.Email,
                NormalizedEmail = normalizedEmail,
                CodeHash = codeHash,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(options.Value.PasswordResetValidMinutes),
                LastCodeSentAtUtc = now,
                Attempts = 0
            });
        }
        else
        {
            existing.CodeHash = codeHash;
            existing.ExpiresAtUtc = now.AddMinutes(options.Value.PasswordResetValidMinutes);
            existing.LastCodeSentAtUtc = now;
            existing.Attempts = 0;
            existing.UsedAtUtc = null;
        }

        await context.SaveChangesAsync(cancellationToken);
        await DispatchCodeAsync(user.Email, code, cancellationToken);
        logger.LogInformation("Password reset code sent to {Email}", user.Email);
        activity.SetOutcome("code_sent");

        return ApiResponse.Ok(GenericResetMessage);
    }

    public async Task<ApiResponse> ResetPasswordAsync(
        ResetPasswordRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.reset_password");

        if (!string.Equals(request.NewPassword, request.ConfirmPassword, StringComparison.Ordinal))
        {
            activity.SetOutcome("validation_error");
            return ApiResponse.Fail(
                "Passwords do not match.",
                ApiErrorType.Validation,
                new Dictionary<string, string[]> { ["ConfirmPassword"] = ["Passwords do not match."] });
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            activity.SetOutcome("invalid_or_expired");
            return ApiResponse.Fail("Invalid or expired code.", ApiErrorType.Unauthorized);
        }

        var normalizedEmail = NormalizeEmail(request.Email);
        var reset = await context.PasswordResets
            .Where(x => x.NormalizedEmail == normalizedEmail && x.UsedAtUtc == null)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (reset is null || reset.ExpiresAtUtc <= now)
        {
            activity.SetOutcome("invalid_or_expired");
            return ApiResponse.Fail("Invalid or expired code.", ApiErrorType.Unauthorized);
        }

        if (reset.Attempts >= options.Value.MaxOtpAttempts)
        {
            activity.SetOutcome("too_many_attempts");
            return ApiResponse.Fail("Too many attempts. Request a new code.", ApiErrorType.TooManyRequest);
        }

        if (!otpService.VerifyOtp(request.Code, reset.CodeHash))
        {
            reset.Attempts++;
            logger.LogWarning("Invalid password reset code attempt {Attempts} for {Email}", reset.Attempts, request.Email);
            activity.SetOutcome("invalid_code");
            await context.SaveChangesAsync(cancellationToken);
            return ApiResponse.Fail("Invalid or expired code.", ApiErrorType.Unauthorized);
        }

        // Code verified: mint a short-lived Identity token and reset with it immediately.
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!result.Succeeded)
        {
            logger.LogWarning("Password reset rejected for {Email}: {ErrorCodes}", request.Email, string.Join(",", result.Errors.Select(e => e.Code)));
            activity.SetOutcome("policy_rejected");
            return ApiResponse.Fail(
                "Could not reset the password.",
                ApiErrorType.Validation,
                result.Errors
                    .GroupBy(e => e.Code)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        }

        reset.UsedAtUtc = now;
        await context.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Password reset completed for {Email}", request.Email);
        activity.SetUserId(user.Id);
        activity.SetOutcome("completed");
        return ApiResponse.Ok("Password reset successfully.");
    }

    private async Task DispatchCodeAsync(string email, string code, CancellationToken cancellationToken)
    {
        var subject = "Reset your password — MarketFlow";
        var body = $"Your password reset code is {code}. " +
            $"It expires in {options.Value.PasswordResetValidMinutes} minutes. " +
            "If you did not request this, ignore this email.";

        await emailService.SendEmailAsync(email, subject, body, cancellationToken);
    }

    private static string NormalizeEmail(string email)
    {
        return email.Trim().ToUpperInvariant();
    }
}
