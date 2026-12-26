using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class ForgotPasswordRequestDto
{
    public string Email { get; init; } = string.Empty;
}
