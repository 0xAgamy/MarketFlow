namespace MarketFlow.Infrastructure.Logging;


public static class SafeLog
{
    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return string.Empty;

        var clean = Sanitize(email.Trim());
        var atIndex = clean.IndexOf('@');
        if (atIndex <= 0 || atIndex == clean.Length - 1)
            return "***";

        return $"{clean[0]}***@{clean[(atIndex + 1)..]}";
    }

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return new string(value.Where(c => !char.IsControl(c)).ToArray());
    }
}
