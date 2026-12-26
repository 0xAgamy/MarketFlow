namespace MarketFlow.Infrastructure.Options;

public class AuthenticationOptions
{
    public const string SectionName = "Authentication";

    public JwtOptions Jwt { get; set; } = new();

    /// <summary>
    /// Pepper mixed into OTP hashes (HMAC key). Set via Env/config.json "Authentication:OtpPepper";
    /// falls back to a fixed value if empty (see OtpService).
    /// </summary>
    public string OtpPepper { get; set; } = string.Empty;

    public int RefreshTokenDays { get; set; } = 30;

    public int OtpValidMinutes { get; set; } = 10;

    public int PendingRegistrationValidMinutes { get; set; } = 30;

    public int PasswordResetValidMinutes { get; set; } = 15;

    public int ResendCooldownSeconds { get; set; } = 30;

    public int MaxOtpAttempts { get; set; } = 5;

    public int MaxResendCount { get; set; } = 5;
}

public class JwtOptions
{
    public string Issuer { get; set; } = "MarketFlow";

    public string Audience { get; set; } = "MarketFlow.Client";

    public string SigningKey { get; set; } = string.Empty;

    public int ExpiryMinutes { get; set; } = 15;
}
