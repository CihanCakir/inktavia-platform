using System.Diagnostics;
using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Starter.Abstraction.Telemetry;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Aizen.Core.Starter.Abstraction.UnitTests;

public class AizenTelemetryExtensionsTests
{
    private static AizenAppInfo TestAppInfo => new() { Name = "TestService", Type = AppType.Api };

    [Fact]
    public void ShouldExportOtlp_ReturnsFalse_WhenEndpointEnvVarUnset()
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);

        AizenTelemetryExtensions.ShouldExportOtlp().Should().BeFalse();
    }

    [Fact]
    public void ShouldExportOtlp_ReturnsTrue_WhenEndpointEnvVarSet()
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4318");
        try
        {
            AizenTelemetryExtensions.ShouldExportOtlp().Should().BeTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);
        }
    }

    [Fact]
    public void AddAizenTelemetry_MergesMetricsPort_IntoExistingHttpPorts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["HTTP_PORTS"] = "8080";
        builder.Configuration["Telemetry:MetricsPort"] = "9464";

        builder.AddAizenTelemetry(TestAppInfo);

        builder.Configuration["HTTP_PORTS"].Should().Be("8080;9464");
    }

    [Fact]
    public void AddAizenTelemetry_SetsMetricsPort_WhenNoExistingHttpPorts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Telemetry:MetricsPort"] = "9464";

        builder.AddAizenTelemetry(TestAppInfo);

        builder.Configuration["HTTP_PORTS"].Should().Be("9464");
    }

    [Theory]
    [InlineData(AizenTelemetryExtensions.CqrsSourceName)]
    [InlineData(AizenTelemetryExtensions.CacheSourceName)]
    [InlineData(AizenTelemetryExtensions.RemoteCallSourceName)]
    [InlineData("MassTransit")]
    public void AddAizenTelemetry_RegistersExpectedActivitySources(string sourceName)
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);
        var builder = WebApplication.CreateBuilder();

        builder.AddAizenTelemetry(TestAppInfo);
        using var app = builder.Build();
        using var tracerProvider = app.Services.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource(sourceName);
        source.HasListeners().Should().BeTrue();
    }

    [Fact]
    public void AddAizenTelemetry_RegistersMeterProvider_WithoutThrowing()
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);
        var builder = WebApplication.CreateBuilder();

        builder.AddAizenTelemetry(TestAppInfo);
        using var app = builder.Build();

        var act = () => app.Services.GetRequiredService<MeterProvider>();
        act.Should().NotThrow();
    }

    [Fact]
    public void AddAizenTelemetry_WithOtlpEndpointSet_StillBuildsTracerProvider()
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4318");
        try
        {
            var builder = WebApplication.CreateBuilder();

            builder.AddAizenTelemetry(TestAppInfo);
            using var app = builder.Build();

            var act = () => app.Services.GetRequiredService<TracerProvider>();
            act.Should().NotThrow();
        }
        finally
        {
            Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);
        }
    }
}
