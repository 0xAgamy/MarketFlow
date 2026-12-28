using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Enums;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Application.Models;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Data;
using MarketFlow.Infrastructure.Logging;
using MarketFlow.Infrastructure.Telemetry;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MarketFlow.Infrastructure.Services.Authentication;

public class AuthService(
    UserManager<User> userManager,
    IPendingRegistrationService pendingRegistrationService,
    IJwtService jwtService,
    IRefreshTokenService refreshTokenService,
    StoreContext context,
    ILogger<AuthService> logger) : IAuthService
{
    public Task<ApiResponse<RegisterResponseDto>> RegisterAsync(
        RegisterRequestDto request,
        CancellationToken cancellationToken = default)
    {
        return pendingRegistrationService.RegisterAsync(request, cancellationToken);
    }

    public async Task<ApiResponse<LoginResponseDto>> LoginAsync(
        LoginRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.login");

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            logger.LogWarning("Failed login attempt for unknown email {Email}", SafeLog.MaskEmail(request.Email));
            activity.SetOutcome("unknown_user");
            return ApiResponse<LoginResponseDto>.Fail(
                "Invalid email or password.",
                ApiErrorType.Unauthorized);
        }

        if (!user.EmailConfirmed)
        {
            logger.LogWarning("Login blocked for unverified email {Email}", SafeLog.MaskEmail(request.Email));
            activity.SetOutcome("email_not_verified");
            return ApiResponse<LoginResponseDto>.Fail(
                "Please verify your email before signing in.",
                ApiErrorType.Forbidden);
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            logger.LogWarning("Failed login attempt for {Email}: wrong password", SafeLog.MaskEmail(request.Email));
            activity.SetOutcome("invalid_credentials");
            return ApiResponse<LoginResponseDto>.Fail(
                "Invalid email or password.",
                ApiErrorType.Unauthorized);
        }

        var deviceId = string.IsNullOrWhiteSpace(request.DeviceId) ? "default" : request.DeviceId;
        var accessToken = await jwtService.GenerateAccessTokenAsync(user.Id, deviceId, cancellationToken);
        var refreshToken = await refreshTokenService.CreateAsync(
            new CreateRefreshTokenDto
            {
                UserId = user.Id,
                DeviceId = deviceId,
                DeviceName = request.DeviceName,
                DeviceType = request.DeviceType
            },
            cancellationToken);

        var roles = await userManager.GetRolesAsync(user);

        logger.LogInformation("User {UserId} logged in from device {DeviceId}", user.Id, SafeLog.Sanitize(deviceId));
        activity.SetUserId(user.Id);
        activity.SetOutcome("success");

        return ApiResponse<LoginResponseDto>.Ok(
            new LoginResponseDto
            {
                AccessToken = accessToken.Token,
                AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
                RefreshToken = refreshToken.Token,
                RefreshTokenExpiresAtUtc = refreshToken.ExpiresAtUtc,
                UserId = user.Id,
                DisplayName = string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? string.Empty : user.DisplayName,
                Email = user.Email ?? string.Empty,
                ProfileImageUrl = null,
                Roles = roles.ToArray()
            },
            "Login successful.");
    }

    public Task<ApiResponse<RegisterResponseDto>> SendOtpAsync(
        SendOtpRequestDto request,
        CancellationToken cancellationToken = default)
    {

        return pendingRegistrationService.ResendOtpAsync(
            new ResendEmailOtpRequestDto { Email = request.Email },
            cancellationToken);
    }

    public Task<ApiResponse<RegisterResponseDto>> ResendOtpAsync(
        ResendEmailOtpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        return pendingRegistrationService.ResendOtpAsync(request, cancellationToken);
    }

    public Task<ApiResponse> VerifyEmailAsyc(
        VerifyEmailOtpRequestDto request,
        CancellationToken cancellationToken = default)
    {
        return pendingRegistrationService.VerifyEmailAsync(request, cancellationToken);
    }

    public async Task<ApiResponse<RefreshAccessTokenResponseDto>> RefreshAcescTokenAsync(
        RefreshAccessTokenResponseDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.refresh");

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            activity.SetOutcome("invalid_token");
            return ApiResponse<RefreshAccessTokenResponseDto>.Fail(
                "Invalid refresh token.",
                ApiErrorType.Unauthorized);
        }

        var rotation = await refreshTokenService.RotateAsync(request.RefreshToken, cancellationToken);

        if (rotation.Status == RefreshTokenRotationStatus.Reused)
            logger.LogWarning("Refresh token reuse detected for user {UserId} device {DeviceId}; all sessions revoked", rotation.UserId, SafeLog.Sanitize(rotation.DeviceId));
        else if (rotation.Status == RefreshTokenRotationStatus.Invalid)
            logger.LogDebug("Refresh token rotation rejected as invalid");
        activity.SetOutcome(rotation.Status switch
        {
            RefreshTokenRotationStatus.Rotated => "rotated",
            RefreshTokenRotationStatus.Reused => "reused",
            _ => "invalid"
        });
        activity.SetUserId(rotation.UserId);

        return rotation.Status switch
        {
            RefreshTokenRotationStatus.Rotated => await ToRefreshResponseAsync(rotation, cancellationToken),
            RefreshTokenRotationStatus.Reused => ApiResponse<RefreshAccessTokenResponseDto>.Fail(
                "Session revoked due to refresh token reuse.",
                ApiErrorType.Unauthorized),
            _ => ApiResponse<RefreshAccessTokenResponseDto>.Fail(
                "Invalid refresh token.",
                ApiErrorType.Unauthorized)
        };
    }

    public async Task<ApiResponse> RevokeAllSessionsAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.revoke_all_sessions");

        if (await userManager.FindByIdAsync(userId) is null)
        {
            activity.SetOutcome("user_not_found");
            return ApiResponse.Fail("User not found.", ApiErrorType.NotFound);
        }

        await refreshTokenService.RevokeAllAsync(userId, cancellationToken);
        logger.LogInformation("All sessions revoked for user {UserId}", userId);
        activity.SetUserId(userId);
        activity.SetOutcome("revoked");
        return ApiResponse.Ok("All sessions revoked.");
    }

    public async Task<ApiResponse> DeleteAccountAsync(
        string userId,
        DeleteAccountRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.delete_account");

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            activity.SetOutcome("user_not_found");
            return ApiResponse.Fail("User not found.", ApiErrorType.NotFound);
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            logger.LogWarning("Failed delete-account attempt for user {UserId}: wrong password", userId);
            activity.SetOutcome("invalid_credentials");
            return ApiResponse.Fail("Invalid password.", ApiErrorType.Unauthorized);
        }

        await refreshTokenService.RevokeAllAsync(user.Id, cancellationToken);

        var resets = await context.PasswordResets
            .Where(x => x.UserId == user.Id)
            .ToListAsync(cancellationToken);
        context.PasswordResets.RemoveRange(resets);
        await context.SaveChangesAsync(cancellationToken);

        var result = await userManager.DeleteAsync(user);
        if (!result.Succeeded)
        {
            return ApiResponse.Fail(
                "Could not delete the account.",
                ApiErrorType.Validation,
                result.Errors
                    .GroupBy(e => e.Code)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        }

        logger.LogInformation("Account deleted for user {UserId}", userId);
        activity.SetUserId(userId);
        activity.SetOutcome("deleted");
        return ApiResponse.Ok("Account deleted.");
    }

    public async Task<ApiResponse> LogoutAsync(
        LogoutRequestDto request,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySources.Auth.StartActivity("auth.logout");

        var revoked = await refreshTokenService.RevokeByTokenAsync(request.RefreshToken, cancellationToken);
        logger.LogInformation("Logout requested; refresh token revoked: {Revoked}", revoked);
        activity.SetOutcome(revoked ? "revoked" : "not_found");
        return ApiResponse.Ok("Logged out successfully.");
    }

    private async Task<ApiResponse<RefreshAccessTokenResponseDto>> ToRefreshResponseAsync(
        RefreshTokenRotationResultDto rotation,
        CancellationToken cancellationToken)
    {
        var accessToken = await jwtService.GenerateAccessTokenAsync(
            rotation.UserId,
            rotation.DeviceId,
            cancellationToken);

        return ApiResponse<RefreshAccessTokenResponseDto>.Ok(
            new RefreshAccessTokenResponseDto
            {
                AccessToken = accessToken.Token,
                AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
                RefreshToken = rotation.NewToken?.Token ?? string.Empty,
                RefreshTokenExpiresAtUtc = rotation.NewToken?.ExpiresAtUtc ?? DateTime.MinValue
            });
    }
}
