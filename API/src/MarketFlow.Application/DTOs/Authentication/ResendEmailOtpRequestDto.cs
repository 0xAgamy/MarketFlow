using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class ResendEmailOtpRequestDto
{
    public string Email { get; init; } = string.Empty;

}
