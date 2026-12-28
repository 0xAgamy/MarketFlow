using MarketFlow.Infrastructure.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MarketFlow.Api.Extensions;

public static class OpenTelemetryExtensions
{

    public static bool AddOpenTelemetryMonitoring(this IServiceCollection services, OpenTelemetryOptions options)
    {
        if (!options.Enabled)
            return false;

        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint))
            return false;

        var samplingRatio = Math.Clamp(options.SamplingRatio, 0.0, 1.0);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(options.ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddEntityFrameworkCoreInstrumentation()
                .AddSource("MarketFlow.Auth")
                .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(samplingRatio)))
                .AddOtlpExporter(exp => exp.Endpoint = endpoint))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter(exp => exp.Endpoint = endpoint));

        return true;
    }
}
