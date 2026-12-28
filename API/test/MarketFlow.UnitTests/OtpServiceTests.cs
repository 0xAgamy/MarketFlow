using AwesomeAssertions;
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

        otp.Should().HaveLength(6);
        otp.All(char.IsDigit).Should().BeTrue();
    }

    [Fact]
    public void HashOtp_is_deterministic_for_same_pepper()
    {
        var service = CreateService();

        service.HashOtp("123456").Should().Be(service.HashOtp("123456"));
    }

    [Fact]
    public void HashOtp_differs_with_different_pepper()
    {
        CreateService("pepper-one").HashOtp("123456")
            .Should().NotBe(CreateService("pepper-two").HashOtp("123456"));
    }

    [Fact]
    public void VerifyOtp_accepts_correct_code_and_rejects_wrong_code()
    {
        var service = CreateService();
        var hash = service.HashOtp("042069");

        service.VerifyOtp("042069", hash).Should().BeTrue();
        service.VerifyOtp("123456", hash).Should().BeFalse();
        service.VerifyOtp("042069", string.Empty).Should().BeFalse();
    }
}
