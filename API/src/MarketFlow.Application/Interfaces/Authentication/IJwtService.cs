using System;
using MarketFlow.Application.DTOs.Authentication;

namespace MarketFlow.Application.Interfaces.Authentication;

public interface IJwtService
{
    Task<AccessTokenResultDto> GenerateAccessTokenAsync(
        string userId,
        string? deviceId,
        CancellationToken cancellationToken = default
    );
}
