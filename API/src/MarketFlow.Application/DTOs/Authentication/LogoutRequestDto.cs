using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class LogoutRequestDto
{
    public string RefreshToken { get; init; } = string.Empty;

}
