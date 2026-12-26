using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Models;

namespace MarketFlow.Application.Interfaces.Authentication;

public interface IAuthService
{
    Task<ApiResponse<RegisterResponseDto>> RegisterAsync(
        RegisterRequestDto request,
        CancellationToken cancellationToken = default);


    Task<ApiResponse<LoginResponseDto>> LoginAsync(
        LoginRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ApiResponse<RegisterResponseDto>> SendOtpAsync(
        SendOtpRequestDto request,
        CancellationToken cancellationToken = default);


    Task<ApiResponse<RegisterResponseDto>> ResendOtpAsync(
        ResendEmailOtpRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ApiResponse> VerifyEmailAsyc(
        VerifyEmailOtpRequestDto request,
        CancellationToken cancellationToken = default
    );

    Task<ApiResponse<RefreshAccessTokenResponseDto>> RefreshAcescTokenAsync(
        RefreshAccessTokenResponseDto request,
        CancellationToken cancellationToken = default
    );


    Task<ApiResponse> RevokeAllSessionsAsync(
        string userId,
        CancellationToken cancellationToken = default
    );

    Task<ApiResponse> DeleteAccountAsync(
        string userId,
        DeleteAccountRequestDto request,
        CancellationToken cancellationToken = default
    );

    Task<ApiResponse> LogoutAsync(
        LogoutRequestDto request,
        CancellationToken cancellationToken = default
    );


}
