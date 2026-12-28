using System.Diagnostics;
using System.Text;
using MarketFlow.Api.Extensions;
using MarketFlow.Api.Middlewares;
using MarketFlow.Infrastructure;
using MarketFlow.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Context;

// Bootstrap logger: captures failures before the real (config-driven) logger exists.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.LoadExternalConfiguration(args);
    builder.Host.UseSerilog((context, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "MarketFlow"));

    builder.Services.AddApiServices();
    builder.Services.AddInfrastructure(builder.Configuration);

    var otelOptions = builder.Configuration.GetSection(OpenTelemetryOptions.SectionName)
        .Get<OpenTelemetryOptions>() ?? new OpenTelemetryOptions();
    if (otelOptions.Enabled && !builder.Services.AddOpenTelemetryMonitoring(otelOptions))
    {
        Log.Warning(
            "OpenTelemetry endpoint '{Endpoint}' is not a valid absolute URI; telemetry export is disabled",
            otelOptions.Endpoint);
    }

    var jwtSection = builder.Configuration.GetSection("Authentication:Jwt");
    var signingKey = jwtSection["SigningKey"];
    if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
    {
        throw new InvalidOperationException(
            "Authentication:Jwt:SigningKey must be configured with at least 32 characters (see Env/config.example.json).");
    }

    // AddIdentity (in AddInfrastructure) registers the cookie scheme as default;
    // explicitly make Bearer the default so [Authorize] endpoints expect JWTs.
    builder.Services.AddAuthentication(options =>
        {
            options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        })
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ValidIssuer = jwtSection["Issuer"] ?? "MarketFlow",
                ValidAudience = jwtSection["Audience"] ?? "MarketFlow.Client",
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
            };
        });
    builder.Services.AddAuthorization();

    var app = builder.Build();

    app.Use(async (context, next) =>
    {
        // Prefer the OpenTelemetry TraceId so logs correlate with traces in the
        // dashboard; fall back to Kestrel's TraceIdentifier when no activity exists.
        var correlationId = Activity.Current?.TraceId.ToString();
        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.All(c => c == '0'))
            correlationId = context.TraceIdentifier;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await next();
        }
    });
    app.UseSerilogRequestLogging();
    app.UseMiddleware<ExceptionMiddleware>();

    app.UseCors(x => x.AllowAnyHeader().AllowAnyMethod()
        .WithOrigins("http://localhost:4200", "https://localhost:4200"));

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseHttpsRedirection();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    await app.MigrateDatabaseAsync();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
