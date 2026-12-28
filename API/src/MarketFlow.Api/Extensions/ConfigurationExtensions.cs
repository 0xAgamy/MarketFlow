namespace MarketFlow.Api.Extensions;

public static class ConfigurationExtensions
{
    public static WebApplicationBuilder LoadExternalConfiguration(this WebApplicationBuilder builder, string[] args)
    {
        var envDirectory = FindEnvDirectory(builder.Environment.ContentRootPath)
            ?? throw new InvalidOperationException(
                "Cannot find Env/config.json file (see Env/config.example.json)");


        builder.Configuration.AddJsonFile(Path.Combine(envDirectory, "appsettings.json"), optional: true);
        builder.Configuration.AddJsonFile(
            Path.Combine(envDirectory, $"appsettings.{builder.Environment.EnvironmentName}.json"),
            optional: true);
        builder.Configuration.AddJsonFile(Path.Combine(envDirectory, "config.json"), optional: false);
        builder.Configuration.AddEnvironmentVariables();
        builder.Configuration.AddCommandLine(args);

        return builder;
    }

    private static string? FindEnvDirectory(string contentRootPath)
    {
        foreach (var start in new[] { contentRootPath, AppContext.BaseDirectory })
        {
            for (var current = new DirectoryInfo(start); current is not null; current = current.Parent)
            {
                var candidate = Path.Combine(current.FullName, "Env");
                if (File.Exists(Path.Combine(candidate, "config.json")))
                    return candidate;
            }
        }
        return null;
    }
}
