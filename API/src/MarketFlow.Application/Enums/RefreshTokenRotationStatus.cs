using System;

namespace MarketFlow.Application.Enums;

public enum RefreshTokenRotationStatus
{
    Rotated = 0,
    Reused = 1,
    Invalid = 2
}
