using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class SendOtpRequestDto
{
    public string Email { get; set; } = string.Empty;
}
