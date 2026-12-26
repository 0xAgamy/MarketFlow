using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Models;

namespace MarketFlow.Application.Interfaces.Authentication;

public interface IPendingRegistrationService
{
    Task<ApiResponse<RegisterResponseDto>> RegisterAsync(
        RegisterRequestDto request,
        CancellationToken cancellationToken = default
    );


    Task<ApiResponse> VerifyEmailAsync(
        VerifyEmailOtpRequestDto request,
        CancellationToken cancellationToken = default
    );

    Task<ApiResponse<RegisterResponseDto>> ResendOtpAsync(
        ResendEmailOtpRequestDto request,
        CancellationToken cancellationToken = default
    );
}
