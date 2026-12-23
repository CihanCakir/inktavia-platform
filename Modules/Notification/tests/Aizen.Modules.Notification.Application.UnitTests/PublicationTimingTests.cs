using Aizen.Modules.Notification.Application.Command.SendNotification;
using Aizen.Modules.Notification.Abstraction.Response;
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

[CollectionDefinition("SR overlap", DisableParallelization = true)]
public class OverlapCollection { }

[Collection("SR overlap")]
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
    public async Task OverlapIsCountedAndFailedCommitReleasesItsSlot()
    {
        var sp = new ServiceCollection();
        sp.AddSingleton(Substitute.For<IRequestClient<AizenPrepareMessage<ServiceRequestPublishedMessage>>>());
        sp.AddSingleton(Substitute.For<IRequestClient<AizenCommitMessage<ServiceRequestPublishedMessage>>>());
        sp.AddSingleton(Substitute.For<IRequestClient<AizenRollbackMessage<ServiceRequestPublishedMessage>>>());
        sp.AddSingleton(Substitute.For<INotificationIdentityRemoteCall>());
        var sender = Substitute.For<ISender>();
        var first = new TaskCompletionSource<SendNotificationResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        sender.Send(Arg.Any<SendNotificationCommand>(), Arg.Any<CancellationToken>())
            .Returns(first.Task, Task.FromResult<SendNotificationResponse>(null!));
        sp.AddSingleton(sender);
        ServiceRequestPublishedMessage Sample() => new()
            { OwnerUserId = 0, ServiceRequestId = 42, RequestCode = "QA", ServiceCategoryCode = "QA", Title = "QA" };
        var capture = new Capture();
        sp.AddSingleton<ILogger<ServiceRequestPublishedConsumer>>(capture);
        await using var provider = sp.BuildServiceProvider();
        var firstRun = new ServiceRequestPublishedConsumer(provider).ExecuteCommitMessage(Sample(), default);
        try
        {
            Assert.False(firstRun.IsCompleted);
            await new ServiceRequestPublishedConsumer(provider).ExecuteCommitMessage(Sample(), default)
                .WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, (await capture.Commit.Task.WaitAsync(TimeSpan.FromSeconds(5)))["ActiveCommitsAtEntry"]);
        }
        finally { first.TrySetException(new InvalidOperationException("test")); }
        await Assert.ThrowsAsync<InvalidOperationException>(() => firstRun);
        var fresh = new Capture();
        sp.AddSingleton<ILogger<ServiceRequestPublishedConsumer>>(fresh);
        await using var second = sp.BuildServiceProvider();
        await new ServiceRequestPublishedConsumer(second).ExecuteCommitMessage(Sample(), default);
        Assert.Equal(1, (await fresh.Commit.Task.WaitAsync(TimeSpan.FromSeconds(5)))["ActiveCommitsAtEntry"]);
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
            Assert.True(Assert.IsType<int>(commit["ActiveCommitsAtEntry"]) >= 1);
            Assert.True(Assert.IsType<double>(commit["CommitWorkMs"]) >= 0);
            Assert.Equal(41L, commit["ServiceRequestId"]);
        }
        finally { await bus.StopAsync(); }
    }
}
