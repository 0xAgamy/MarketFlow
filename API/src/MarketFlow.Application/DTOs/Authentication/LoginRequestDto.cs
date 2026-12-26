using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class LoginRequestDto
{
    public string Password { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DeviceId { get; init; } = string.Empty;

    public string? DeviceName { get; init; }

    public string? DeviceType { get; init; }
}
