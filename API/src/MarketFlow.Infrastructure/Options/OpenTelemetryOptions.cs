namespace MarketFlow.Infrastructure.Options;

public class OpenTelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    public bool Enabled { get; set; } = true;

    public string ServiceName { get; set; } = "MarketFlow.Api";

    public string Endpoint { get; set; } = "http://localhost:4317";

    public double SamplingRatio { get; set; } = 1.0;
}
