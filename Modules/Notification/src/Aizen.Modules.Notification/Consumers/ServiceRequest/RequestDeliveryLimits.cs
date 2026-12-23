using MassTransit;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Modules.Notification.Consumers.ServiceRequest;

/// <summary>Opt-in per-endpoint settings for the isolated development workload.</summary>
public sealed class RequestDeliveryLimits : IConfigureReceiveEndpoint
{
    private readonly int _parallel;
    private readonly int _prefetch;

    private readonly ILogger<RequestDeliveryLimits>? _logger;
    private RequestDeliveryLimits(int parallel, int prefetch, ILogger<RequestDeliveryLimits>? logger)
        => (_parallel, _prefetch, _logger) = (parallel, prefetch, logger);

    public static void Register(IServiceCollection services, IConfiguration configuration, Func<string> readNamespace)
    {
        var parallel = configuration["RequestTrial:Concurrency"];
        var prefetch = configuration["RequestTrial:Prefetch"];
        if (parallel == null && prefetch == null) return;
        // The dev deployment runs with ASPNETCORE_ENVIRONMENT=Production too.
        try
        {
            if (readNamespace().Trim() != "inktavia-dev") return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Never change delivery defaults when the namespace cannot be verified.
            return;
        }
        if (!int.TryParse(parallel, out var concurrency) || concurrency is not (4 or 8 or 16) ||
            !int.TryParse(prefetch, out var limit) || limit is not (8 or 16 or 32) || limit < concurrency)
            throw new InvalidOperationException("Invalid or incomplete RequestTrial settings.");
        services.AddSingleton<IConfigureReceiveEndpoint>(sp =>
            new RequestDeliveryLimits(concurrency, limit, sp.GetService<ILogger<RequestDeliveryLimits>>()));
    }

    public void Configure(string name, IReceiveEndpointConfigurator configurator)
    {
        if (name != "ServiceRequestPublished") return;
        configurator.PrefetchCount = _prefetch;
        configurator.ConcurrentMessageLimit = _parallel;
        _logger?.LogInformation("RequestTrial configured {Queue} concurrency={Concurrency} prefetch={Prefetch}",
            name, _parallel, _prefetch);
    }
}
