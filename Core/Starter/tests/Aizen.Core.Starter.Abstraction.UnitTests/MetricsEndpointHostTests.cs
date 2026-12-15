using Aizen.Core.InfoAccessor.Abstraction;
using Aizen.Core.Starter.Abstraction.Telemetry;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace Aizen.Core.Starter.Abstraction.UnitTests;

// Mirrors exactly what AizenApplication's constructor does, without pulling in a concrete
// AppType subclass (those wire up DB/auth/etc. this test has no business depending on).
file sealed class TestHostApplication : AizenApplication
{
    public TestHostApplication(WebApplication application) : base(application)
    {
    }
}

public class MetricsEndpointHostTests
{
    [Fact]
    public async Task MetricsEndpoint_AnswersOnMetricsPort_And404sOnAppPort()
    {
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);

        var appPort = GetFreeTcpPort();
        var metricsPort = GetFreeTcpPort();

        var builder = WebApplication.CreateBuilder();
        builder.Configuration["HTTP_PORTS"] = appPort.ToString();
        builder.Configuration["Telemetry:MetricsPort"] = metricsPort.ToString();

        builder.AddAizenTelemetry(new AizenAppInfo { Name = "MetricsHostTest", Type = AppType.Api });

        var webApp = builder.Build();
        var hostApp = new TestHostApplication(webApp);

        await hostApp.StartAsync();
        try
        {
            using var client = new HttpClient();

            var metricsResponse = await client.GetAsync($"http://127.0.0.1:{metricsPort}/metrics");
            metricsResponse.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);

            var appPortResponse = await client.GetAsync($"http://127.0.0.1:{appPort}/metrics");
            appPortResponse.StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);
        }
        finally
        {
            await hostApp.StopAsync();
        }
    }

    private static int GetFreeTcpPort()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
