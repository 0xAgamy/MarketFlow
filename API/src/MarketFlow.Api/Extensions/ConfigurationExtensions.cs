namespace MarketFlow.Api.Extensions;

public static class ConfigurationExtensions
{
    public static WebApplicationBuilder LoadExternalConfiguration(this WebApplicationBuilder builder)
    {
        var envConfigPath = FindEnvConfigFile();
        if (envConfigPath is null)
            throw new InvalidOperationException("Cannot find env/config.json file (see env/config.example.json)");

        builder.Configuration.AddJsonFile(envConfigPath);
        return builder;
    }

    private static string? FindEnvConfigFile()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            var candidate = Path.Combine(current.FullName, "env", "config.json");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
