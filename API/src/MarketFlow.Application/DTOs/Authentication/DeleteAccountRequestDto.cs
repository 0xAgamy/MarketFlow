using System;

namespace MarketFlow.Application.DTOs.Authentication;

public class DeleteAccountRequestDto
{
    public string Password { get; init; } = string.Empty;
}
