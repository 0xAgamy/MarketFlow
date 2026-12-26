using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class AccessTokenResultDto
{
    public string Token { get; init; } = string.Empty;
    public DateTime ExpiresAtUtc { get; init; }

}
