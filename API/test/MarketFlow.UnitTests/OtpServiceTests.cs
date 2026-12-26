using MarketFlow.Infrastructure.Options;
using MarketFlow.Infrastructure.Services.Authentication;
using Microsoft.Extensions.Options;

namespace MarketFlow.UnitTests;

public class OtpServiceTests
{
    private static OtpService CreateService(string pepper = "test-pepper")
    {
        return new OtpService(Options.Create(new AuthenticationOptions { OtpPepper = pepper }));
    }

    [Fact]
    public void GenerateOtp_returns_six_digits()
    {
        var otp = CreateService().GenerateOtp();

        Assert.Equal(6, otp.Length);
        Assert.All(otp, c => Assert.True(char.IsDigit(c)));
    }

    [Fact]
    public void HashOtp_is_deterministic_for_same_pepper()
    {
        var service = CreateService();

        Assert.Equal(service.HashOtp("123456"), service.HashOtp("123456"));
    }

    [Fact]
    public void HashOtp_differs_with_different_pepper()
    {
        Assert.NotEqual(
            CreateService("pepper-one").HashOtp("123456"),
            CreateService("pepper-two").HashOtp("123456"));
    }

    [Fact]
    public void VerifyOtp_accepts_correct_code_and_rejects_wrong_code()
    {
        var service = CreateService();
        var hash = service.HashOtp("042069");

        Assert.True(service.VerifyOtp("042069", hash));
        Assert.False(service.VerifyOtp("123456", hash));
        Assert.False(service.VerifyOtp("042069", string.Empty));
    }
}
