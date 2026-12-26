using System.Security.Claims;
using System.Text;
using MarketFlow.Application.DTOs.Authentication;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Domain.Models;
using MarketFlow.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MarketFlow.Infrastructure.Services.Authentication;

public class JwtService : IJwtService
{
    private readonly UserManager<User> _userManager;
    private readonly JwtOptions _jwtOptions;
    private readonly TimeProvider _timeProvider;

    public JwtService(
        UserManager<User> userManager,
        IOptions<AuthenticationOptions> options,
        TimeProvider timeProvider)
    {
        _userManager = userManager;
        _jwtOptions = options.Value.Jwt;
        _timeProvider = timeProvider;

        if (string.IsNullOrWhiteSpace(_jwtOptions.SigningKey) || _jwtOptions.SigningKey.Length < 32)
            throw new InvalidOperationException(
                "Authentication:Jwt:SigningKey must be configured with at least 32 characters.");
    }

    public async Task<AccessTokenResultDto> GenerateAccessTokenAsync(
        string userId,
        string? deviceId,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return new AccessTokenResultDto
            {
                Token = string.Empty,
                ExpiresAtUtc = DateTime.MinValue
            };
        }

        var roles = await _userManager.GetRolesAsync(user);
        var expiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(_jwtOptions.ExpiryMinutes);

        var claims = new List<Claim>
        {
            new("sub", user.Id),
            new("jti", Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrWhiteSpace(user.UserName))
            claims.Add(new(ClaimTypes.Name, user.UserName));
        if (!string.IsNullOrWhiteSpace(user.Email))
            claims.Add(new(ClaimTypes.Email, user.Email));
        if (!string.IsNullOrWhiteSpace(deviceId))
            claims.Add(new("device_id", deviceId));

        foreach (var role in roles)
            claims.Add(new(ClaimTypes.Role, role));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SigningKey));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _jwtOptions.Issuer,
            Audience = _jwtOptions.Audience,
            Expires = expiresAtUtc,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);

        return new AccessTokenResultDto
        {
            Token = token,
            ExpiresAtUtc = expiresAtUtc
        };
    }
}
