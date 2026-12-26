using System.Security.Cryptography;
using System.Text;
using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Enums;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Data;
using MarketFlow.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MarketFlow.Infrastructure.Services.Authentication;

public class RefreshTokenService(
    StoreContext context,
    IOptions<AuthenticationOptions> options,
    TimeProvider timeProvider,
    ILogger<RefreshTokenService> logger) : IRefreshTokenService
{
    public async Task<RefreshTokenResultDto> CreateAsync(
        CreateRefreshTokenDto request,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var token = GenerateToken();
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = request.UserId,
            TokenHash = HashToken(token),
            DeviceId = request.DeviceId,
            DeviceName = request.DeviceName,
            DeviceType = request.DeviceType,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(options.Value.RefreshTokenDays),
            LastUsedAtUtc = now
        };

        context.RefreshTokens.Add(entity);
        await context.SaveChangesAsync(cancellationToken);

        logger.LogDebug("Refresh token created for user {UserId} device {DeviceId}", entity.UserId, entity.DeviceId);

        return new RefreshTokenResultDto
        {
            Token = token,
            ExpiresAtUtc = entity.ExpiresAtUtc
        };
    }

    public async Task<RefreshTokenRotationResultDto> RotateAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return Invalid();

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entity = await context.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == HashToken(token), cancellationToken);

        if (entity is null)
            return Invalid();

        if (entity.IsRevoked)
        {
            // A revoked token was presented again: treat as reuse/theft and
            // revoke every session for this user.
            await RevokeAllActiveAsync(entity.UserId, now, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);

            logger.LogWarning("Refresh token reuse detected for user {UserId} device {DeviceId}; all sessions revoked", entity.UserId, entity.DeviceId);

            return new RefreshTokenRotationResultDto
            {
                Status = RefreshTokenRotationStatus.Reused,
                UserId = entity.UserId,
                DeviceId = entity.DeviceId
            };
        }

        if (entity.IsExpired)
        {
            entity.RevokedAtUtc = now;
            await context.SaveChangesAsync(cancellationToken);
            logger.LogDebug("Refresh token expired for user {UserId}", entity.UserId);
            return Invalid(entity);
        }

        var newToken = GenerateToken();
        var newHash = HashToken(newToken);

        entity.RevokedAtUtc = now;
        entity.LastUsedAtUtc = now;
        entity.ReplacedByTokenHash = newHash;

        var replacement = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = entity.UserId,
            TokenHash = newHash,
            DeviceId = entity.DeviceId,
            DeviceName = entity.DeviceName,
            DeviceType = entity.DeviceType,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(options.Value.RefreshTokenDays),
            LastUsedAtUtc = now
        };
        context.RefreshTokens.Add(replacement);
        await context.SaveChangesAsync(cancellationToken);

        logger.LogDebug("Refresh token rotated for user {UserId} device {DeviceId}", entity.UserId, entity.DeviceId);

        return new RefreshTokenRotationResultDto
        {
            Status = RefreshTokenRotationStatus.Rotated,
            NewToken = new RefreshTokenResultDto
            {
                Token = newToken,
                ExpiresAtUtc = replacement.ExpiresAtUtc
            },
            UserId = entity.UserId,
            DeviceId = entity.DeviceId
        };
    }

    public async Task<bool> RevokeByTokenAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var entity = await context.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == HashToken(token), cancellationToken);
        if (entity is null || entity.IsRevoked)
            return false;

        entity.RevokedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await context.SaveChangesAsync(cancellationToken);
        logger.LogDebug("Refresh token revoked for user {UserId} device {DeviceId}", entity.UserId, entity.DeviceId);
        return true;
    }

    public async Task<bool> RevokeAsync(
        string userId,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var tokens = await context.RefreshTokens
            .Where(x => x.UserId == userId && x.DeviceId == deviceId && x.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        if (tokens.Count == 0)
            return false;

        foreach (var token in tokens)
            token.RevokedAtUtc = now;

        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        await RevokeAllActiveAsync(userId, now, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        logger.LogDebug("All refresh tokens revoked for user {UserId}", userId);
    }

    private async Task RevokeAllActiveAsync(string userId, DateTime now, CancellationToken cancellationToken)
    {
        var tokens = await context.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
            token.RevokedAtUtc = now;
    }

    private static RefreshTokenRotationResultDto Invalid(RefreshToken? entity = null)
    {
        return new RefreshTokenRotationResultDto
        {
            Status = RefreshTokenRotationStatus.Invalid,
            UserId = entity?.UserId ?? string.Empty,
            DeviceId = entity?.DeviceId ?? string.Empty
        };
    }

    private static string GenerateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
