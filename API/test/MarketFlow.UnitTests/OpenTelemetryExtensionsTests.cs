using AwesomeAssertions;
using MarketFlow.Api.Extensions;
using MarketFlow.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketFlow.UnitTests;

public class OpenTelemetryExtensionsTests
{
    [Fact]
    public void Options_bind_the_opentelemetry_section()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OpenTelemetry:Enabled"] = "true",
                ["OpenTelemetry:ServiceName"] = "MarketFlow.Api",
                ["OpenTelemetry:Endpoint"] = "http://localhost:4317",
                ["OpenTelemetry:SamplingRatio"] = "0.25"
            })
            .Build();

        var options = configuration.GetSection("OpenTelemetry").Get<OpenTelemetryOptions>();

        options.Should().NotBeNull();
        options!.Enabled.Should().BeTrue();
        options.ServiceName.Should().Be("MarketFlow.Api");
        options.Endpoint.Should().Be("http://localhost:4317");
        options.SamplingRatio.Should().Be(0.25);
    }

    [Fact]
    public void AddOpenTelemetryMonitoring_with_invalid_endpoint_registers_nothing()
    {
        var services = new ServiceCollection();
        var options = new OpenTelemetryOptions { Enabled = true, Endpoint = "not-a-valid-uri" };

        var registered = services.AddOpenTelemetryMonitoring(options);

        registered.Should().BeFalse();
        services.Should().BeEmpty();
    }

    [Fact]
    public void AddOpenTelemetryMonitoring_when_disabled_registers_nothing()
    {
        var services = new ServiceCollection();
        var options = new OpenTelemetryOptions { Enabled = false };

        var registered = services.AddOpenTelemetryMonitoring(options);

        registered.Should().BeFalse();
        services.Should().BeEmpty();
    }

    [Fact]
    public void AddOpenTelemetryMonitoring_with_valid_endpoint_registers_services()
    {
        var services = new ServiceCollection();
        var options = new OpenTelemetryOptions { Enabled = true, Endpoint = "http://localhost:4317" };

        var registered = services.AddOpenTelemetryMonitoring(options);

        registered.Should().BeTrue();
        services.Should().NotBeEmpty();
    }
}
