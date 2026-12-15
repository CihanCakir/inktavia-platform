using Aizen.Core.Starter.Abstraction.Telemetry;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Routing;

namespace Aizen.Core.Starter.Abstraction;

public abstract class AizenApplication : IHost, IApplicationBuilder, IEndpointRouteBuilder, IAsyncDisposable
{
    private readonly WebApplication _application;

    protected AizenApplication(WebApplication application)
    {
        _application = application;

        var metricsPort = _application.Configuration.GetSection("Telemetry").Get<AizenTelemetryOptions>()?.MetricsPort
                           ?? new AizenTelemetryOptions().MetricsPort;
        // AllowAnonymous: several hosts set a global FallbackPolicy requiring an authenticated user
        // on every endpoint (Core.Auth BuilderExtensions). Prometheus has no JWT to present, and this
        // endpoint only exists on the metrics port anyway (RequireHost), which no ingress routes to.
        _application.MapPrometheusScrapingEndpoint("/metrics").RequireHost($"*:{metricsPort}").AllowAnonymous();
    }

    public void Dispose()
    {
        ((IDisposable)_application).Dispose();
    }

    public Task StartAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return _application.StartAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return _application.StopAsync(cancellationToken);
    }

    public IServiceProvider Services => _application.Services;

    public IApplicationBuilder Use(Func<RequestDelegate, RequestDelegate> middleware)
    {
        return ((IApplicationBuilder)_application).Use(middleware);
    }

    public IApplicationBuilder New()
    {
        return ((IApplicationBuilder)_application).New();
    }

    public RequestDelegate Build()
    {
        return ((IApplicationBuilder)_application).Build();
    }

    public IServiceProvider ApplicationServices
    {
        get => ((IApplicationBuilder)_application).ApplicationServices;
        set => ((IApplicationBuilder)_application).ApplicationServices = value;
    }

    public IFeatureCollection ServerFeatures => ((IApplicationBuilder)_application).ServerFeatures;

    public IDictionary<string, object?> Properties => ((IApplicationBuilder)_application).Properties;

    public IApplicationBuilder CreateApplicationBuilder()
    {
        return ((IEndpointRouteBuilder)_application).CreateApplicationBuilder();
    }

    public IServiceProvider ServiceProvider => ((IEndpointRouteBuilder)_application).ServiceProvider;

    public ICollection<EndpointDataSource> DataSources => ((IEndpointRouteBuilder)_application).DataSources;

    public IWebHostEnvironment Environment => _application.Environment;

    public ValueTask DisposeAsync()
    {
        return _application.DisposeAsync();
    }
}