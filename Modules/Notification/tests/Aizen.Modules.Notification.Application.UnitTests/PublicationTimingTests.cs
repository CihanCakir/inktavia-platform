using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Modules.Notification.Abstraction.RemoteCall;
using Aizen.Modules.Notification.Consumers.ServiceRequest;
using Aizen.Modules.ServiceRequest.Abstraction.Message;
using MassTransit;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Aizen.Modules.Notification.Application.UnitTests;

public sealed class PublicationTimingTests
{
    private sealed class Capture : ILogger<ServiceRequestPublishedConsumer>
    {
        public TaskCompletionSource<Dictionary<string, object?>> Prepare { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<Dictionary<string, object?>> Commit { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format)
        {
            if (state is not IEnumerable<KeyValuePair<string, object?>> fields) return;
            var data = fields.ToDictionary();
            if (data.ContainsKey("SendToPrepareMs")) Prepare.TrySetResult(data);
            if (data.ContainsKey("SendToCommitMs")) Commit.TrySetResult(data);
        }
    }

    [Fact]
    public async Task BothEnvelopesHaveTimingWithRealMassTransitScope()
    {
        var capture = new Capture();
        var services = new ServiceCollection();
        services.AddSingleton<ILogger<ServiceRequestPublishedConsumer>>(capture);
        services.AddSingleton(Substitute.For<ISender>());
        services.AddSingleton(Substitute.For<INotificationIdentityRemoteCall>());
        services.AddMassTransit(cfg =>
        {
            cfg.AddConsumer<ServiceRequestPublishedConsumer>();
            cfg.UsingInMemory((ctx, bus) => bus.ConfigureEndpoints(ctx));
        });
        await using var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<IBusControl>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await bus.StartAsync(timeout.Token);
        try
        {
            await bus.Publish(new AizenPrepareMessage<ServiceRequestPublishedMessage>
            {
                Id = Guid.NewGuid().ToString(),
                Message = new ServiceRequestPublishedMessage
                {
                    PublishedAt = DateTimeOffset.UtcNow.AddSeconds(-2), ServiceRequestId = 41,
                    RequestCode = "QA", ServiceCategoryCode = "QA", Title = "QA"
                }
            }, timeout.Token);
            var prepare = await capture.Prepare.Task.WaitAsync(timeout.Token);
            var commit = await capture.Commit.Task.WaitAsync(timeout.Token);
            Assert.True(Assert.IsType<double>(prepare["PublishedToSendMs"]) >= 1900);
            Assert.True(Assert.IsType<double>(prepare["SendToPrepareMs"]) >= 0);
            Assert.True(Assert.IsType<double>(commit["SendToCommitMs"]) >= 0);
            Assert.True(Assert.IsType<double>(prepare["ReceiveToPrepareMs"]) >= 0);
            Assert.True(Assert.IsType<double>(commit["ReceiveToCommitMs"]) >= 0);
            Assert.True(prepare.ContainsKey("PrepareTransitMs") && commit.ContainsKey("CommitTransitMs"));
            Assert.Equal(41L, commit["ServiceRequestId"]);
        }
        finally { await bus.StopAsync(); }
    }
}
