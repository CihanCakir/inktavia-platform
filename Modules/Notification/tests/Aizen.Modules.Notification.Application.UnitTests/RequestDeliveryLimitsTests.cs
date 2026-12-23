using Aizen.Modules.Notification.Consumers.ServiceRequest;
using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Aizen.Modules.Notification.Application.UnitTests;

public sealed class RequestDeliveryLimitsTests
{
    private static IConfiguration Config(string? parallel, string? prefetch) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RequestTrial:Concurrency"] = parallel,
            ["RequestTrial:Prefetch"] = prefetch
        }).Build();

    [Fact]
    public void NoSettingsMeansNoRegistrationOrFilesystemAccess()
    {
        var services = new ServiceCollection();
        RequestDeliveryLimits.Register(services, Config(null, null), () => throw new IOException());
        Assert.Empty(services);
    }

    [Theory]
    [InlineData("4", "16")]
    [InlineData("8", "8")]
    [InlineData("8", "16")]
    [InlineData("8", "32")]
    [InlineData("16", "16")]
    public void OnlyThePublishedQueueGetsBothValues(string parallel, string prefetch)
    {
        var services = new ServiceCollection();
        RequestDeliveryLimits.Register(services, Config(parallel, prefetch), () => "inktavia-dev\n");
        using var provider = services.BuildServiceProvider();
        var limits = provider.GetRequiredService<IConfigureReceiveEndpoint>();
        var endpoint = Substitute.For<IReceiveEndpointConfigurator>();
        limits.Configure("ServiceRequestCreated", endpoint);
        Assert.Empty(endpoint.ReceivedCalls());
        limits.Configure("ServiceRequestPublished", endpoint);
        endpoint.Received(1).PrefetchCount = int.Parse(prefetch);
        endpoint.Received(1).ConcurrentMessageLimit = int.Parse(parallel);
    }

    [Theory]
    [InlineData("16", "8", "inktavia-dev")]
    [InlineData("1", "16", "inktavia-dev")]
    [InlineData("4", null, "inktavia-dev")]
    [InlineData(null, "32", "inktavia-dev")]
    [InlineData("4", "64", "inktavia-dev")]
    public void DisallowsUnsafeOverrides(string? parallel, string? prefetch, string ns)
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => RequestDeliveryLimits.Register(services, Config(parallel, prefetch), () => ns));
        Assert.Empty(services);
    }

    [Fact]
    public void UnknownNamespacePreservesBusDefaults()
    {
        var services = new ServiceCollection();
        RequestDeliveryLimits.Register(services, Config("8", "32"), () => "inktavia-prod");
        RequestDeliveryLimits.Register(services, Config("8", "32"), () => throw new IOException());
        Assert.Empty(services);
    }

    private sealed class Capture : IConfigureReceiveEndpoint
    {
        public IReceiveEndpointConfigurator? Endpoint { get; private set; }
        public void Configure(string name, IReceiveEndpointConfigurator cfg)
        {
            if (name == "ServiceRequestPublished") Endpoint = cfg;
        }
    }

    [Fact]
    public async Task RabbitConfigurationUsesRealFormatterAndConsumerBeforeStartingTransport()
    {
        var services = new ServiceCollection();
        services.AddMassTransit(x =>
        {
            x.SetEndpointNameFormatter(new Aizen.Core.Messagebus.Extensions.CustomEndpointNameFormatter(new()));
            x.AddConsumer<ServiceRequestPublishedConsumer>();
            x.UsingRabbitMq((context, cfg) => cfg.ConfigureEndpoints(context));
        });
        RequestDeliveryLimits.Register(services, Config("4", "32"), () => "inktavia-dev");
        var capture = new Capture();
        services.AddSingleton<IConfigureReceiveEndpoint>(capture);
        await using var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<IBusControl>();
        Assert.NotNull(capture.Endpoint);
        Assert.Equal(4, capture.Endpoint.ConcurrentMessageLimit);
        Assert.Equal(32, capture.Endpoint.PrefetchCount);
    }
}
