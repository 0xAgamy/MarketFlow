using System.Security.Claims;
using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Application.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MarketFlow.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(IAuthService authService, IPasswordService passwordService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.RegisterAsync(request, cancellationToken);
        return FromResult(response, StatusCodes.Status201Created);
    }

    [HttpPost("verify-email")]
    public async Task<IActionResult> VerifyEmail(VerifyEmailOtpRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.VerifyEmailAsyc(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("resend-otp")]
    public async Task<IActionResult> ResendOtp(ResendEmailOtpRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.ResendOtpAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("send-otp")]
    public async Task<IActionResult> SendOtp(SendOtpRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.SendOtpAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.LoginAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshAccessTokenResponseDto request, CancellationToken cancellationToken)
    {
        var response = await authService.RefreshAcescTokenAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(LogoutRequestDto request, CancellationToken cancellationToken)
    {
        var response = await authService.LogoutAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequestDto request, CancellationToken cancellationToken)
    {
        var response = await passwordService.RequestResetAsync(request, cancellationToken);
        return FromResult(response);
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequestDto request, CancellationToken cancellationToken)
    {
        var response = await passwordService.ResetPasswordAsync(request, cancellationToken);
        return FromResult(response);
    }

    [Authorize]
    [HttpPost("revoke-all-sessions")]
    public async Task<IActionResult> RevokeAllSessions(CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
            return FromResult(ApiResponse.Fail("Unauthorized.", ApiErrorType.Unauthorized));

        var response = await authService.RevokeAllSessionsAsync(userId, cancellationToken);
        return FromResult(response);
    }

    [Authorize]
    [HttpDelete("account")]
    public async Task<IActionResult> DeleteAccount(DeleteAccountRequestDto request, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null)
            return FromResult(ApiResponse.Fail("Unauthorized.", ApiErrorType.Unauthorized));

        var response = await authService.DeleteAccountAsync(userId, request, cancellationToken);
        return FromResult(response);
    }

    private string? GetCurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
    }

    private IActionResult FromResult<T>(ApiResponse<T> response, int successStatusCode = StatusCodes.Status200OK)
    {
        return new ObjectResult(response)
        {
            StatusCode = response.Success ? successStatusCode : StatusCodeFor(response.ErrorType)
        };
    }

    private IActionResult FromResult(ApiResponse response)
    {
        return new ObjectResult(response)
        {
            StatusCode = response.Success ? StatusCodes.Status200OK : StatusCodeFor(response.ErrorType)
        };
    }

    private static int StatusCodeFor(ApiErrorType errorType)
    {
        return errorType switch
        {
            ApiErrorType.Validation => StatusCodes.Status400BadRequest,
            ApiErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ApiErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ApiErrorType.NotFound => StatusCodes.Status404NotFound,
            ApiErrorType.Conflict => StatusCodes.Status409Conflict,
            ApiErrorType.TooManyRequest => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest
        };
    }
}
