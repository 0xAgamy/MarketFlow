using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Models;

namespace MarketFlow.Application.Interfaces.Authentication;

public interface IPasswordService
{
    Task<ApiResponse> RequestResetAsync(
        ForgotPasswordRequestDto request,
        CancellationToken cancellationToken = default
    );


    Task<ApiResponse> ResetPasswordAsync(
        ResetPasswordRequestDto request,
        CancellationToken cancellationToken = default
    );
}
