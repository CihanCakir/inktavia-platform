using Aizen.Core.Messagebus.Abstraction.Consumers;
using Aizen.Core.Messagebus.Abstraction.Messages;
using Aizen.Core.Realtime.Abstraction.Interfaces;
using Aizen.Core.Realtime.Abstraction.Models;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;

namespace Aizen.Core.Realtime.MessageConsumers;

// Realtime is a one-way bridge. Awaiting a second delivery on this same endpoint
// can occupy every delivery slot before the first commit can run.
public class RealtimeEventConsumer<TMessage, TResult> : IAizenMessageConsumer<TMessage>
    where TMessage : AizenBaseMessage
    where TResult : AizenMessageResult, new()
{
    private readonly IRealtimeEventIngress _ingress;

    public RealtimeEventConsumer(IServiceProvider sp)
        => _ingress = sp.GetRequiredService<IRealtimeEventIngress>();

    public Task Consume(ConsumeContext<AizenPrepareMessage<TMessage>> context)
        => Deliver(context, context.Message.Id, context.Message.Message);

    // Accept already queued envelopes and replies from old replicas during rolling updates.
    public Task Consume(ConsumeContext<AizenCommitMessage<TMessage>> context)
        => Deliver(context, context.Message.Id, context.Message.Message);

    public Task Consume(ConsumeContext<AizenRollbackMessage<TMessage>> context)
        => ReplyIfRequested(context, new TResult
        {
            Id = context.Message.Id,
            IsSuccess = false,
            Exception = new AizenMessageError
            {
                IsRollbacked = true,
                Message = context.Message.Exception?.Message ?? string.Empty
            }
        });

    private async Task Deliver(ConsumeContext context, string id, TMessage message)
    {
        var evt = new EventDto
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString() : id,
            AggregateId = string.Empty,
            Type = typeof(TMessage).Name,
            Data = message
        };
        // Do not acknowledge or send success until ingress finishes. Exceptions
        // escape to MassTransit so failed deliveries remain visible to operators.
        await _ingress.PublishDomainEventAsync(evt, context.CancellationToken);
        await ReplyIfRequested(context, new TResult { Id = evt.Id, IsSuccess = true });
    }

    private static Task ReplyIfRequested(ConsumeContext context, TResult result)
        => context.RequestId.HasValue && context.ResponseAddress != null
            ? context.RespondAsync(result)
            : Task.CompletedTask;
}
