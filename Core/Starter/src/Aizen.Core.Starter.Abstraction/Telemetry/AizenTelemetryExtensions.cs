using Aizen.Core.InfoAccessor.Abstraction;
using MassTransit.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Aizen.Core.Starter.Abstraction.Telemetry;

public static class AizenTelemetryExtensions
{
    // Three Aizen-authored ActivitySources carry real signal (see AizenServiceDecorator in Core.IOC,
    // the only place that still starts spans by hand): CQRS handlers, cache calls, outbound remote calls.
    // UnitOfWork/Repository/Validator and the generic Service* markers are decorated too but were never
    // given their own span today (Elastic wrapped everything uniformly with low-value spans); Messagebus
    // and Scheduler have no hand-rolled span today either — MassTransit's own ActivitySource
    // (registered below) already covers consume/publish, and Scheduler's only Elastic reference was an
    // unused `using`. So only these three names are registered as Aizen sources.
    public const string CqrsSourceName = "Aizen.CQRS";
    public const string CacheSourceName = "Aizen.Cache";
    public const string RemoteCallSourceName = "Aizen.RemoteCall";

    // Extracted so the gate itself (not the SDK's internal exporter pipeline, which has no public
    // introspection) is what the registration test asserts on.
    public static bool ShouldExportOtlp() =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT"));

    public static WebApplicationBuilder AddAizenTelemetry(this WebApplicationBuilder builder, AizenAppInfo appInfo)
    {
        var options = builder.Configuration.GetSection("Telemetry").Get<AizenTelemetryOptions>()
                      ?? new AizenTelemetryOptions();

        // Rides the same mechanism the Dockerfile already uses for the app port (ASPNETCORE_HTTP_PORTS, which
        // surfaces here as config key "HTTP_PORTS") instead of an explicit Kestrel Listen() call: Kestrel
        // treats any explicit code-configured endpoint as a full replacement for the URL/port-list-based
        // endpoints, so adding one would silently drop the app port. Appending to the same port LIST keeps
        // both bound. Only takes effect when "urls"/ASPNETCORE_URLS is not set (true for every Docker/K8s
        // deployment here, which is what matters for Prometheus scraping); local `dotnet run` under a
        // launchSettings URL is unaffected.
        var existingHttpPorts = builder.Configuration["HTTP_PORTS"];
        builder.Configuration["HTTP_PORTS"] = string.IsNullOrWhiteSpace(existingHttpPorts)
            ? options.MetricsPort.ToString()
            : $"{existingHttpPorts};{options.MetricsPort}";

        var resourceBuilder = ResourceBuilder.CreateDefault()
            .AddService(serviceName: appInfo.Name, serviceVersion: string.IsNullOrWhiteSpace(appInfo.Version) ? null : appInfo.Version)
            .AddAttributes(new[] { new KeyValuePair<string, object>("deployment.environment", builder.Environment.EnvironmentName) });

        var exportOtlp = ShouldExportOtlp();

        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing =>
            {
                tracing
                    .SetResourceBuilder(resourceBuilder)
                    .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(options.TraceSampleRatio)))
                    .AddSource(CqrsSourceName)
                    .AddSource(CacheSourceName)
                    .AddSource(RemoteCallSourceName)
                    .AddSource(DiagnosticHeaders.DefaultListenerName) // MassTransit native consume/publish spans
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddNpgsql()
                    .AddRedisInstrumentation(); // connection attached later via StackExchangeRedisInstrumentation DI (AizenDistributedCache)

                if (exportOtlp)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .SetResourceBuilder(resourceBuilder)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddProcessInstrumentation()
                    .AddNpgsqlInstrumentation()
                    .AddMeter("MassTransit")
                    .AddPrometheusExporter();

                if (exportOtlp)
                {
                    metrics.AddOtlpExporter();
                }
            });

        return builder;
    }
}
