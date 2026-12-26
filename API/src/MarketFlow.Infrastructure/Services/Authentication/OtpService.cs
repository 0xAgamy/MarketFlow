using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MarketFlow.Application.Interfaces.Authentication;
using MarketFlow.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace MarketFlow.Infrastructure.Services.Authentication;

public class OtpService : IOtpService
{
    private const string FallbackPepper = "MarketFlow.Otp.v1";

    private readonly byte[] _key;

    public OtpService(IOptions<AuthenticationOptions> options)
    {
        var pepper = options.Value.OtpPepper;
        if (string.IsNullOrWhiteSpace(pepper))
            pepper = FallbackPepper;

        _key = SHA256.HashData(Encoding.UTF8.GetBytes(pepper));
    }

    public string GenerateOtp()
    {
        return RandomNumberGenerator.GetInt32(0, 1_000_000)
            .ToString("D6", CultureInfo.InvariantCulture);
    }

    public string HashOtp(string otp)
    {
        return Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(otp)));
    }

    public bool VerifyOtp(string otp, string otpHash)
    {
        if (string.IsNullOrEmpty(otp) || string.IsNullOrEmpty(otpHash))
            return false;

        var candidateHash = HashOtp(otp);
        return candidateHash.Length == otpHash.Length
            && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(candidateHash),
                Encoding.UTF8.GetBytes(otpHash));
    }
}
