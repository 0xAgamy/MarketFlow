using System;

namespace MarketFlow.Application.Models;

public enum ApiErrorType
{
    None = 0,
    Validation = 1,
    Unauthorized = 2,
    Forbidden = 3,
    NotFound = 4,
    Conflict = 5,
    TooManyRequest = 6
}
