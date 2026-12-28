using System.Diagnostics;

namespace MarketFlow.Infrastructure.Telemetry;

public static class ActivitySources
{
    public static readonly ActivitySource Auth = new("MarketFlow.Auth", "1.0.0");
}

public static class ActivityExtensions
{
    public static void SetOutcome(this Activity? activity, string outcome)
    {
        activity?.SetTag("auth.outcome", outcome);
    }

    public static void SetUserId(this Activity? activity, string? userId)
    {
        if (!string.IsNullOrEmpty(userId))
            activity?.SetTag("user.id", userId);
    }
}
