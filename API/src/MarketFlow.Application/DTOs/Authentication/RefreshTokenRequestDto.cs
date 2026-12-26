using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class RefreshTokenRequestDto
{
    public string RefreshToken { get; init; } = string.Empty;

}
