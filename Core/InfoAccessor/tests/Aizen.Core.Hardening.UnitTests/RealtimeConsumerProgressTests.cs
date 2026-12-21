using System.Threading.Channels;
using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Core.Realtime.Abstraction.Models;
using Aizen.Core.Realtime.MessageConsumers;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.Hardening.UnitTests;

public sealed class RealtimeConsumerProgressTests
{
    public sealed class Notice : AizenBaseMessage
    {
        public int Number { get; set; }
    }

    public sealed class Bridge(IServiceProvider services)
        : RealtimeEventConsumer<Notice, AizenMessageResult>(services);

    private sealed class Ingress : IRealtimeEventIngress
    {
        public Channel<EventDto> Events { get; } = Channel.CreateUnbounded<EventDto>();

        public Task PublishDomainEventAsync(EventDto evt, CancellationToken ct)
            => Events.Writer.WriteAsync(evt, ct).AsTask();
    }

    [Fact]
    public async Task A_single_delivery_slot_must_allow_the_bridge_to_finish_and_accept_more_messages()
    {
        var sink = new Ingress();
        var services = new ServiceCollection();
        services.AddSingleton<IRealtimeEventIngress>(sink);
        services.AddMassTransit(x =>
        {
            x.AddConsumer<Bridge>();
            x.UsingInMemory((context, bus) =>
            {
                bus.ReceiveEndpoint("bridge", endpoint =>
                {
                    endpoint.PrefetchCount = 1;
                    endpoint.ConcurrentMessageLimit = 1;
                    endpoint.ConfigureConsumer<Bridge>(context);
                });
            });
        });
        await using var provider = services.BuildServiceProvider();
        var bus = provider.GetRequiredService<IBusControl>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var ct = timeout.Token;
        await bus.StartAsync(ct);
        try
        {
            for (int i = 1; i <= 16; ++i)
                await bus.Publish(new AizenPrepareMessage<Notice>
                    { Id = i.ToString(), Message = new Notice { Number = i } }, ct);

            var delivered = new List<int>();
            for (int i = 1; i <= 16; ++i)
            {
                var evt = await sink.Events.Reader.ReadAsync(ct);
                Assert.Equal(nameof(Notice), evt.Type);
                var notice = Assert.IsType<Notice>(evt.Data);
                Assert.Equal(notice.Number.ToString(), evt.Id);
                delivered.Add(notice.Number);
            }
            Assert.Equal(Enumerable.Range(1, 16), delivered.Order());

            // Old producers may still have directed Commit envelopes waiting at rollout.
            var client = bus.CreateRequestClient<AizenCommitMessage<Notice>>(new Uri("queue:bridge"));
            var reply = await client.GetResponse<AizenMessageResult>(new AizenCommitMessage<Notice>
                { Id = "pending", Message = new Notice { Number = 17 } }, ct);
            Assert.True(reply.Message.IsSuccess);
            Assert.Equal("pending", reply.Message.Id);
            Assert.Equal(17, Assert.IsType<Notice>((await sink.Events.Reader.ReadAsync(ct)).Data).Number);
            var rollback = bus.CreateRequestClient<AizenRollbackMessage<Notice>>(new Uri("queue:bridge"));
            var failed = await rollback.GetResponse<AizenMessageResult>(new AizenRollbackMessage<Notice>
                { Id = "failed", Message = new Notice { Number = 18 }, Exception = new() { Message = "failed" } }, ct);
            Assert.False(failed.Message.IsSuccess);
            Assert.Equal("failed", failed.Message.Id);
            Assert.True(failed.Message.Exception.IsRollbacked);
            Assert.False(sink.Events.Reader.TryRead(out _));
        }
        finally
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await bus.StopAsync(stop.Token);
        }
    }
}
